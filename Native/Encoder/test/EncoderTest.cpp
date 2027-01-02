// Encodes a moving pattern from a real D3D12 or D3D11 device, paced like a game, and reports latency.
// Usage: encoder_test <d3d12|d3d11> <width> <height> <fps> <seconds> <bitrate> [output.h264]
//        encoder_test restart <d3d12|d3d11> <width> <height> <count>   fails when graphics memory is not given back
#include "FrameSource.h"

#include <algorithm>
#include <chrono>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <thread>

#include <pdh.h>
#include <timeapi.h>

using namespace remote;

namespace {

constexpr int kPatterns = 8;

// A static high-frequency background with a moving bar: real games are neither flat nor pure noise.
std::vector<uint32_t> MakePattern(int width, int height, int index) {
    std::vector<uint32_t> pixels(static_cast<size_t>(width) * height);
    for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++) {
            uint32_t c = 0xFF000000u | ((x * 255 / width) << 16) | ((y * 255 / height) << 8) | (((x ^ y) & 63) * 2);
            const int bar = index * width / kPatterns;
            if (x >= bar && x < bar + width / 16) c = 0xFFFF2020u;  // BGRA in memory: red
            pixels[static_cast<size_t>(y) * width + x] = c;
        }
    return pixels;
}

ComPtr<IDXGIAdapter1> PickAdapter() {
    ComPtr<IDXGIFactory4> factory;
    CreateDXGIFactory1(IID_PPV_ARGS(&factory));
    ComPtr<IDXGIAdapter1> best, adapter;
    SIZE_T bestMemory = 0;
    for (UINT i = 0; factory->EnumAdapters1(i, &adapter) != DXGI_ERROR_NOT_FOUND; i++) {
        DXGI_ADAPTER_DESC1 desc;
        adapter->GetDesc1(&desc);
        if (!(desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) && desc.DedicatedVideoMemory > bestMemory) {
            bestMemory = desc.DedicatedVideoMemory;
            best = adapter;
        }
    }
    return best;
}

struct TestDevice {
    virtual ~TestDevice() = default;
    virtual std::unique_ptr<FrameSource> Source() = 0;
    virtual void* Texture(int index) = 0;
};

struct TestD3D11 : TestDevice {
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11Texture2D> textures[kPatterns];

    TestD3D11(int width, int height) {
        D3D11CreateDevice(PickAdapter().Get(), D3D_DRIVER_TYPE_UNKNOWN, nullptr, 0, nullptr, 0, D3D11_SDK_VERSION,
                          &device, nullptr, nullptr);
        for (int i = 0; i < kPatterns; i++) {
            auto pixels = MakePattern(width, height, i);
            D3D11_TEXTURE2D_DESC desc{};
            desc.Width = width;
            desc.Height = height;
            desc.MipLevels = desc.ArraySize = desc.SampleDesc.Count = 1;
            desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            desc.BindFlags = D3D11_BIND_SHADER_RESOURCE;
            D3D11_SUBRESOURCE_DATA data{pixels.data(), static_cast<UINT>(width * 4), 0};
            device->CreateTexture2D(&desc, &data, &textures[i]);
        }
    }
    std::unique_ptr<FrameSource> Source() override { return CreateD3D11Source(device.Get()); }
    void* Texture(int i) override { return textures[i].Get(); }
};

struct TestD3D12 : TestDevice {
    ComPtr<ID3D12Device> device;
    ComPtr<ID3D12CommandQueue> queue;
    ComPtr<ID3D12Fence> fence;
    UINT64 value = 0;
    ComPtr<ID3D12Resource> textures[kPatterns];

    UINT64 Run(ID3D12CommandList* list) {
        queue->ExecuteCommandLists(1, &list);
        queue->Signal(fence.Get(), ++value);
        return value;
    }

    TestD3D12(int width, int height) {
        D3D12CreateDevice(PickAdapter().Get(), D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&device));
        D3D12_COMMAND_QUEUE_DESC queueDesc{D3D12_COMMAND_LIST_TYPE_DIRECT};
        device->CreateCommandQueue(&queueDesc, IID_PPV_ARGS(&queue));
        device->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&fence));
        ComPtr<ID3D12CommandAllocator> allocator;
        ComPtr<ID3D12GraphicsCommandList> list;
        device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&allocator));
        device->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, allocator.Get(), nullptr, IID_PPV_ARGS(&list));

        D3D12_RESOURCE_DESC desc{};
        desc.Dimension = D3D12_RESOURCE_DIMENSION_TEXTURE2D;
        desc.Width = width;
        desc.Height = height;
        desc.DepthOrArraySize = desc.MipLevels = 1;
        desc.SampleDesc.Count = 1;
        desc.Format = DXGI_FORMAT_B8G8R8A8_TYPELESS;  // what Unity uses for an sRGB render texture
        D3D12_PLACED_SUBRESOURCE_FOOTPRINT footprint;
        UINT64 total = 0;
        device->GetCopyableFootprints(&desc, 0, 1, 0, &footprint, nullptr, nullptr, &total);
        D3D12_HEAP_PROPERTIES gpu{D3D12_HEAP_TYPE_DEFAULT}, cpu{D3D12_HEAP_TYPE_UPLOAD};
        D3D12_RESOURCE_DESC bufferDesc{};
        bufferDesc.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
        bufferDesc.Width = total;
        bufferDesc.Height = bufferDesc.DepthOrArraySize = bufferDesc.MipLevels = 1;
        bufferDesc.SampleDesc.Count = 1;
        bufferDesc.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
        ComPtr<ID3D12Resource> uploads[kPatterns];
        for (int i = 0; i < kPatterns; i++) {
            device->CreateCommittedResource(&gpu, D3D12_HEAP_FLAG_NONE, &desc, D3D12_RESOURCE_STATE_COPY_DEST, nullptr,
                                            IID_PPV_ARGS(&textures[i]));
            device->CreateCommittedResource(&cpu, D3D12_HEAP_FLAG_NONE, &bufferDesc, D3D12_RESOURCE_STATE_GENERIC_READ,
                                            nullptr, IID_PPV_ARGS(&uploads[i]));
            auto pixels = MakePattern(width, height, i);
            uint8_t* mapped = nullptr;
            uploads[i]->Map(0, nullptr, reinterpret_cast<void**>(&mapped));
            for (int y = 0; y < height; y++)
                memcpy(mapped + static_cast<size_t>(y) * footprint.Footprint.RowPitch, &pixels[static_cast<size_t>(y) * width],
                       static_cast<size_t>(width) * 4);
            uploads[i]->Unmap(0, nullptr);
            D3D12_TEXTURE_COPY_LOCATION to{textures[i].Get(), D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX, {}};
            D3D12_TEXTURE_COPY_LOCATION from{uploads[i].Get(), D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT, {}};
            from.PlacedFootprint = footprint;
            list->CopyTextureRegion(&to, 0, 0, 0, &from, nullptr);
            D3D12_RESOURCE_BARRIER barrier{};
            barrier.Transition = {textures[i].Get(), 0, D3D12_RESOURCE_STATE_COPY_DEST, D3D12_RESOURCE_STATE_COPY_SOURCE};
            list->ResourceBarrier(1, &barrier);
        }
        list->Close();
        const UINT64 done = Run(list.Get());
        while (fence->GetCompletedValue() < done) Sleep(1);
    }
    std::unique_ptr<FrameSource> Source() override {
        return CreateD3D12Source(device.Get(), fence.Get(),
                                 [this](ID3D12GraphicsCommandList* list, ID3D12Resource*) { return Run(list); });
    }
    void* Texture(int i) override { return textures[i].Get(); }
};

double Percentile(std::vector<double>& v, double p) {
    if (v.empty()) return 0;
    std::sort(v.begin(), v.end());
    return v[min(v.size() - 1, static_cast<size_t>(v.size() * p))];
}

double ProcessCpuSeconds() {
    FILETIME a, b, k, u;
    GetProcessTimes(GetCurrentProcess(), &a, &b, &k, &u);
    auto t = [](FILETIME f) { return ((static_cast<uint64_t>(f.dwHighDateTime) << 32) | f.dwLowDateTime) / 1e7; };
    return t(k) + t(u);
}

// What the Task Manager shows for this process. DXGI's QueryVideoMemoryInfo leaves out memory that no object of ours
// holds any more, which is just what a leak looks like. Negative when unknown.
double GpuMemoryMb() {
    Sleep(500);  // the counter lags behind
    PDH_HQUERY query = nullptr;
    PDH_HCOUNTER counter = nullptr;
    const std::wstring path = L"\\GPU Process Memory(pid_" + std::to_wstring(GetCurrentProcessId()) + L"_*)\\Dedicated Usage";
    if (PdhOpenQueryW(nullptr, 0, &query) != ERROR_SUCCESS) return -1;
    double sum = -1;
    DWORD size = 0, count = 0;
    if (PdhAddEnglishCounterW(query, path.c_str(), 0, &counter) == ERROR_SUCCESS && PdhCollectQueryData(query) == ERROR_SUCCESS) {
        PdhGetFormattedCounterArrayW(counter, PDH_FMT_LARGE, &size, &count, nullptr);
        std::vector<uint8_t> buffer(size);
        auto* items = reinterpret_cast<PDH_FMT_COUNTERVALUE_ITEM_W*>(buffer.data());
        if (size > 0 && PdhGetFormattedCounterArrayW(counter, PDH_FMT_LARGE, &size, &count, items) == ERROR_SUCCESS) {
            sum = 0;
            for (DWORD i = 0; i < count; i++) sum += items[i].FmtValue.largeValue / 1048576.0;
        }
    }
    PdhCloseQuery(query);
    return sum;
}

std::unique_ptr<TestDevice> MakeDevice(const char* api, int width, int height) {
    if (!strcmp(api, "d3d11")) return std::make_unique<TestD3D11>(width, height);
    return std::make_unique<TestD3D12>(width, height);
}

// A new resolution, frame rate or orientation replaces the encoder while the editor's device lives on.
int Restart(const char* api, int width, int height, int count) {
    MFStartup(MF_VERSION, MFSTARTUP_LITE);  // the editor uses Media Foundation too, so it never shuts down completely
    auto device = MakeDevice(api, width, height);
    auto run = [&] {
        H264Encoder encoder;
        auto source = device->Source();
        EncoderConfig config;
        config.adapter = source->Adapter();
        config.width = width;
        config.height = height;
        if (!encoder.Start(config, [&] { return source->Open(encoder); })) return printf("FAIL %s\n", encoder.Error().c_str()), false;
        Packet packet;
        for (int i = 0; i < 3; i++) {
            const int slot = encoder.AcquireSlot();
            std::function<bool()> wait;
            if (slot < 0 || !source->Copy(slot, device->Texture(i), wait)) return puts("FAIL copy"), false;
            encoder.Submit(slot, i, NowUs(), wait);
            if (!encoder.WaitPacket(2000, packet)) return puts("FAIL no picture"), false;
        }
        // The editor destroys the encoder while its sending thread waits for a packet.
        std::thread waiting([&] { encoder.WaitPacket(2000, packet); });
        Sleep(5);
        const int64_t cancelled = NowUs();
        encoder.Cancel();
        waiting.join();
        if (NowUs() - cancelled > 100'000) return puts("FAIL waiting thread was not woken up"), false;
        source.reset();
        return true;
    };
    if (!run()) return 1;  // the driver keeps some memory after its first use
    const double before = GpuMemoryMb();
    const int64_t start = NowUs();
    for (int i = 0; i < count; i++)
        if (!run()) return 1;
    const double each = (NowUs() - start) / 1000.0 / count, after = GpuMemoryMb(), grown = after - before;
    if (before < 0 || after < 0) return puts("FAIL cannot read the graphics memory"), 1;
    printf("restart %s %dx%d x%d | %.0f ms each | memory %.0f MB, grown by %.1f MB\n", api, width, height, count, each, before, grown);
    return grown < 40 ? 0 : 1;
}

}  // namespace

int main(int argc, char** argv) {
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (argc == 6 && !strcmp(argv[1], "restart")) return Restart(argv[2], atoi(argv[3]), atoi(argv[4]), atoi(argv[5]));
    if (argc < 7) return puts("encoder_test <d3d12|d3d11> <width> <height> <fps> <seconds> <bitrate> [file]"), 2;
    timeBeginPeriod(1);
    const int width = atoi(argv[2]), height = atoi(argv[3]), fps = atoi(argv[4]), seconds = atoi(argv[5]);
    auto device = MakeDevice(argv[1], width, height);

    H264Encoder encoder;
    auto source = device->Source();
    EncoderConfig config;
    config.adapter = source->Adapter();
    config.width = width;
    config.height = height;
    config.fps = fps;
    config.bitrate = atoi(argv[6]);
    if (!encoder.Start(config, [&] { return source->Open(encoder); })) return printf("FAIL %s\n", encoder.Error().c_str()), 1;

    FILE* file = argc > 7 ? fopen(argv[7], "wb") : nullptr;
    std::vector<double> latency;
    size_t bytes = 0, maxPacket = 0;
    int keyFrames = 0;
    std::atomic<bool> done{false};
    std::thread reader([&] {
        Packet p;
        while (true) {
            if (!encoder.WaitPacket(100, p)) {
                if (done || !encoder.Error().empty()) break;
                continue;
            }
            latency.push_back((p.encodedUs - p.submitUs) / 1000.0);
            bytes += p.data.size();
            maxPacket = max(maxPacket, p.data.size());
            keyFrames += p.keyFrame;
            if (file) fwrite(p.data.data(), 1, p.data.size(), file);
        }
    });

    const double cpu = ProcessCpuSeconds();
    const int total = fps * seconds;
    auto next = std::chrono::steady_clock::now();
    for (int i = 0; i < total; i++) {
        if (i == total / 2) encoder.RequestKeyFrame();  // recovery path
        const int slot = encoder.AcquireSlot();
        if (slot >= 0) {
            const int64_t now = NowUs();
            std::function<bool()> wait;
            if (source->Copy(slot, device->Texture((i / 4) % kPatterns), wait)) encoder.Submit(slot, i, now, wait);
            else encoder.ReleaseSlot(slot);
        }
        next += std::chrono::microseconds(1'000'000 / fps);
        std::this_thread::sleep_until(next);
    }
    std::this_thread::sleep_for(std::chrono::milliseconds(300));
    done = true;
    reader.join();
    const double cpuUsed = ProcessCpuSeconds() - cpu;
    if (file) fclose(file);

    const EncoderStats s = encoder.Stats();
    printf("%s | %s %dx%d@%d | submitted %llu encoded %llu dropped %llu keyframes %d\n", encoder.Name().c_str(), argv[1],
           width, height, fps, s.submitted, s.encoded, s.dropped, keyFrames);
    printf("latency ms p50 %.2f p95 %.2f p99 %.2f max %.2f | %.1f Mbps, largest %zu KB | cpu %.1f%% of one core\n",
           Percentile(latency, .5), Percentile(latency, .95), Percentile(latency, .99), Percentile(latency, 1),
           bytes * 8.0 / seconds / 1e6, maxPacket / 1024, cpuUsed * 100 / seconds);
    if (!encoder.Error().empty()) printf("ERROR %s\n", encoder.Error().c_str());
    source.reset();
    encoder.Stop();
    return s.encoded == s.submitted && s.dropped == 0 && encoder.Error().empty() ? 0 : 1;
}
