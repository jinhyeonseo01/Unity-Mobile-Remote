#pragma once
#include <d3d11_4.h>
#include <dxgi1_2.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mftransform.h>
#include <codecapi.h>
#include <strmif.h>
#include <wrl/client.h>

#include <atomic>
#include <condition_variable>
#include <cstdint>
#include <deque>
#include <functional>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

namespace remote {

using Microsoft::WRL::ComPtr;

struct EncoderConfig {
    LUID adapter{};
    uint32_t width = 0;
    uint32_t height = 0;
    uint32_t fps = 60;
    uint32_t bitrate = 20'000'000;
};

struct Packet {
    std::vector<uint8_t> data;  // Annex B
    uint64_t frameId = 0;
    int64_t submitUs = 0;  // when the frame was handed to the encoder
    int64_t encodedUs = 0;
    bool keyFrame = false;
};

struct EncoderStats {
    uint64_t submitted = 0;
    uint64_t encoded = 0;
    uint64_t dropped = 0;
};

// Monotonic microseconds, same clock as System.Diagnostics.Stopwatch.
int64_t NowUs();

// Hardware H.264 encoder on its own D3D11 device. A frame enters through one of a few shared
// BGRA textures; everything up to the compressed bitstream stays on the GPU.
class H264Encoder {
public:
    static constexpr int kSlotCount = 4;

    struct Slot {
        ComPtr<ID3D11Texture2D> bgra;
        ComPtr<ID3D11Texture2D> nv12;
        ComPtr<ID3D11VideoProcessorInputView> inputView;
        ComPtr<ID3D11VideoProcessorOutputView> outputView;
        HANDLE shared = nullptr;  // NT handle to bgra, opened by the source device
        bool busy = false;
    };

    H264Encoder() = default;
    ~H264Encoder();
    H264Encoder(const H264Encoder&) = delete;
    H264Encoder& operator=(const H264Encoder&) = delete;

    // `open` opens the shared textures (SlotHandle) on the source device; it returns false when it cannot.
    bool Start(const EncoderConfig& config, const std::function<bool()>& open);
    // Accepts no more frames and wakes up WaitPacket at once. Safe while other threads use the encoder.
    void Cancel();
    // Also frees everything. No other thread may use the encoder any more.
    void Stop();

    // Returns -1 when every slot is in flight; the caller then skips the frame.
    int AcquireSlot();
    void ReleaseSlot(int slot);
    HANDLE SlotHandle(int slot) const { return slots_[slot].shared; }

    // `wait` blocks until the source GPU copy into the slot finished; it runs on the encoder thread.
    void Submit(int slot, uint64_t frameId, int64_t submitUs, std::function<bool()> wait);

    bool WaitPacket(int timeoutMs, Packet& out);
    void RequestKeyFrame() { keyFrameRequested_ = true; }
    void SetBitrate(uint32_t bitrate) { pendingBitrate_ = bitrate; }

    EncoderStats Stats() const;
    std::string Name() const { return name_; }
    std::string Error() const;

private:
    struct Job {
        int slot;
        uint64_t frameId;
        int64_t submitUs;
        std::function<bool()> wait;
    };

    bool CreateDevice();
    bool CreateSharedTextures();
    bool CreateConverter();
    bool CreateTransform();
    void InputLoop();
    void EventLoop();
    bool Feed(const Job& job);
    void Drain();
    void Fail(const char* what, HRESULT hr);
    bool SetCodecValue(const GUID& key, uint32_t value);
    bool SetCodecBool(const GUID& key, bool value);

    EncoderConfig config_;
    ComPtr<ID3D11Device> device_;
    ComPtr<ID3D11DeviceContext> context_;
    ComPtr<ID3D11VideoDevice> videoDevice_;
    ComPtr<ID3D11VideoContext> videoContext_;
    ComPtr<ID3D11VideoProcessorEnumerator> vpEnum_;
    ComPtr<ID3D11VideoProcessor> vp_;
    ComPtr<IMFDXGIDeviceManager> manager_;
    ComPtr<IMFTransform> transform_;
    ComPtr<IMFMediaEventGenerator> events_;
    ComPtr<ICodecAPI> codec_;
    Slot slots_[kSlotCount];
    std::string name_;

    mutable std::mutex mutex_;
    std::condition_variable inputCv_;
    std::condition_variable packetCv_;
    std::deque<Job> jobs_;
    std::deque<Job> inFlight_;  // encoder keeps order: no B-frames
    std::deque<Packet> packets_;
    int needInput_ = 0;
    bool stopping_ = false;
    std::string error_;
    EncoderStats stats_;
    std::atomic<bool> keyFrameRequested_{false};
    std::atomic<uint32_t> pendingBitrate_{0};

    std::thread inputThread_;
    std::thread eventThread_;
    bool mfStarted_ = false;
};

}  // namespace remote
