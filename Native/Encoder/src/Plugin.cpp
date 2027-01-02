// C API used by the Unity editor package. All functions are safe to call from any thread.
#include "FrameSource.h"

#include <cstring>
#include <map>
#include <optional>

#include "IUnityGraphics.h"
#include "IUnityGraphicsD3D11.h"
#include "IUnityGraphicsD3D12.h"
#include "IUnityInterface.h"

using namespace remote;

namespace {

struct Session {
    H264Encoder encoder;  // declared first: destroyed after the source that uses its textures
    std::unique_ptr<FrameSource> source;
    std::optional<Packet> tooLarge;  // waits for a larger buffer; only the waiting thread uses it
};

struct FrameRequest {
    int session;
    void* texture;
    uint64_t frameId;
};

IUnityInterfaces* g_unity = nullptr;
int g_eventId = 0;
std::mutex g_mutex;
std::map<int, std::shared_ptr<Session>> g_sessions;
int g_nextSession = 1;
std::string g_lastError;

std::shared_ptr<Session> Find(int id) {
    std::lock_guard lock(g_mutex);
    auto it = g_sessions.find(id);
    return it == g_sessions.end() ? nullptr : it->second;
}

void SetError(const std::string& text) {
    std::lock_guard lock(g_mutex);
    g_lastError = text;
}

int CopyText(const std::string& text, char* buffer, int capacity) {
    if (buffer && capacity > 0) {
        const int n = min(static_cast<int>(text.size()), capacity - 1);
        memcpy(buffer, text.data(), n);
        buffer[n] = 0;
    }
    return static_cast<int>(text.size());
}

std::unique_ptr<FrameSource> CreateSource() {
    if (auto* d3d12 = g_unity ? g_unity->Get<IUnityGraphicsD3D12v7>() : nullptr; d3d12 && d3d12->GetDevice()) {
        return CreateD3D12Source(d3d12->GetDevice(), d3d12->GetFrameFence(),
                                 [d3d12](ID3D12GraphicsCommandList* list, ID3D12Resource* source) {
                                     UnityGraphicsD3D12ResourceState state{source, D3D12_RESOURCE_STATE_COPY_SOURCE,
                                                                           D3D12_RESOURCE_STATE_COPY_SOURCE};
                                     return d3d12->ExecuteCommandList(list, 1, &state);
                                 });
    }
    if (auto* d3d11 = g_unity ? g_unity->Get<IUnityGraphicsD3D11>() : nullptr; d3d11 && d3d11->GetDevice())
        return CreateD3D11Source(d3d11->GetDevice());
    return nullptr;
}

// Runs on Unity's render thread right after the frame was drawn.
void UNITY_INTERFACE_API OnRenderEvent(int, void* data) {
    std::unique_ptr<FrameRequest> request(static_cast<FrameRequest*>(data));
    if (!request) return;
    auto session = Find(request->session);
    if (!session) return;
    const int slot = session->encoder.AcquireSlot();
    if (slot < 0) return;
    const int64_t now = NowUs();
    std::function<bool()> wait;
    if (!session->source->Copy(slot, request->texture, wait)) return session->encoder.ReleaseSlot(slot);
    session->encoder.Submit(slot, request->frameId, now, std::move(wait));
}

void DestroyAll() {
    std::map<int, std::shared_ptr<Session>> sessions;
    {
        std::lock_guard lock(g_mutex);
        sessions.swap(g_sessions);
    }
    for (auto& [id, session] : sessions) session->encoder.Cancel();
}

void UNITY_INTERFACE_API OnGraphicsEvent(UnityGfxDeviceEventType type) {
    if (type == kUnityGfxDeviceEventShutdown || type == kUnityGfxDeviceEventBeforeReset) DestroyAll();
}

}  // namespace

extern "C" {

struct RemotePacketInfo {
    uint64_t frameId;
    int64_t submitUs;
    int64_t encodedUs;
    int32_t size;
    int32_t keyFrame;
};

struct RemoteEncoderStats {
    uint64_t submitted, encoded, dropped;
};

void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces* interfaces) {
    g_unity = interfaces;
    if (auto* graphics = interfaces->Get<IUnityGraphics>()) {
        g_eventId = graphics->ReserveEventIDRange(1);
        graphics->RegisterDeviceEventCallback(OnGraphicsEvent);
    }
}

void UNITY_INTERFACE_EXPORT UNITY_INTERFACE_API UnityPluginUnload() {
    DestroyAll();
    if (auto* graphics = g_unity ? g_unity->Get<IUnityGraphics>() : nullptr)
        graphics->UnregisterDeviceEventCallback(OnGraphicsEvent);
    g_unity = nullptr;
}

// Returns a session id, or 0 with the reason in RemoteEncoder_GetError(0).
int UNITY_INTERFACE_EXPORT RemoteEncoder_Create(int width, int height, int fps, int bitrate) {
    auto session = std::make_shared<Session>();
    session->source = CreateSource();
    if (!session->source) return SetError("The editor must run on Direct3D 12 or 11"), 0;
    EncoderConfig config;
    config.adapter = session->source->Adapter();
    config.width = width;
    config.height = height;
    config.fps = fps;
    config.bitrate = bitrate;
    if (!session->encoder.Start(config, [&] { return session->source->Open(session->encoder); }))
        return SetError(session->encoder.Error()), 0;
    std::lock_guard lock(g_mutex);
    const int id = g_nextSession++;
    g_sessions[id] = std::move(session);
    return id;
}

// A thread that waits for a packet keeps the session alive until it returns, so wake it up instead of letting
// its time run out: the encoder and its graphics memory are gone sooner, and the caller waits less.
void UNITY_INTERFACE_EXPORT RemoteEncoder_Destroy(int id) {
    std::shared_ptr<Session> session;
    {
        std::lock_guard lock(g_mutex);
        auto it = g_sessions.find(id);
        if (it == g_sessions.end()) return;
        session = std::move(it->second);
        g_sessions.erase(it);
    }
    session->encoder.Cancel();
}

UNITY_INTERFACE_EXPORT void* RemoteEncoder_GetRenderEvent() { return reinterpret_cast<void*>(OnRenderEvent); }
int UNITY_INTERFACE_EXPORT RemoteEncoder_GetEventId() { return g_eventId; }

// The returned pointer is consumed by exactly one render event.
UNITY_INTERFACE_EXPORT void* RemoteEncoder_PrepareFrame(int id, void* texture, uint64_t frameId) {
    return new FrameRequest{id, texture, frameId};
}

// Copies the next packet. Returns 1 on success, 0 on timeout, -1 when the session is gone or failed,
// -2 when `capacity` is too small: `info` has the size, and the next call returns the same packet. One thread only.
int UNITY_INTERFACE_EXPORT RemoteEncoder_WaitPacket(int id, int timeoutMs, uint8_t* buffer, int capacity,
                                                    RemotePacketInfo* info) {
    auto session = Find(id);
    if (!session) return -1;
    Packet packet;
    if (session->tooLarge) {
        packet = std::move(*session->tooLarge);
        session->tooLarge.reset();
    } else if (!session->encoder.WaitPacket(timeoutMs, packet)) {
        return session->encoder.Error().empty() ? 0 : -1;
    }
    *info = {packet.frameId, packet.submitUs, packet.encodedUs, static_cast<int32_t>(packet.data.size()),
             packet.keyFrame ? 1 : 0};
    if (static_cast<int>(packet.data.size()) > capacity) {
        session->tooLarge = std::move(packet);
        return -2;
    }
    memcpy(buffer, packet.data.data(), packet.data.size());
    return 1;
}

void UNITY_INTERFACE_EXPORT RemoteEncoder_RequestKeyFrame(int id) {
    if (auto session = Find(id)) session->encoder.RequestKeyFrame();
}

void UNITY_INTERFACE_EXPORT RemoteEncoder_SetBitrate(int id, int bitrate) {
    if (auto session = Find(id)) session->encoder.SetBitrate(bitrate);
}

void UNITY_INTERFACE_EXPORT RemoteEncoder_GetStats(int id, RemoteEncoderStats* stats) {
    *stats = {};
    if (auto session = Find(id)) {
        const EncoderStats s = session->encoder.Stats();
        *stats = {s.submitted, s.encoded, s.dropped};
    }
}

int UNITY_INTERFACE_EXPORT RemoteEncoder_GetError(int id, char* buffer, int capacity) {
    if (id == 0) {
        std::lock_guard lock(g_mutex);
        return CopyText(g_lastError, buffer, capacity);
    }
    auto session = Find(id);
    return CopyText(session ? session->encoder.Error() : "Session closed", buffer, capacity);
}

int UNITY_INTERFACE_EXPORT RemoteEncoder_GetName(int id, char* buffer, int capacity) {
    auto session = Find(id);
    return CopyText(session ? session->encoder.Name() : "", buffer, capacity);
}

}  // extern "C"
