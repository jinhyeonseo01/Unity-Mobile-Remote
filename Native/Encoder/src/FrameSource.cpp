#include "FrameSource.h"

namespace remote {
namespace {

constexpr DWORD kCopyTimeoutMs = 500;

struct Event {
    HANDLE handle = CreateEventW(nullptr, FALSE, FALSE, nullptr);
    ~Event() { CloseHandle(handle); }
};

template <class Fence>
bool WaitForFence(Fence* fence, HANDLE event, UINT64 value) {
    const ULONGLONG deadline = GetTickCount64() + kCopyTimeoutMs;
    while (fence->GetCompletedValue() < value) {
        const ULONGLONG now = GetTickCount64();
        // The loop also covers a stale signal left over from an earlier value.
        if (now >= deadline || FAILED(fence->SetEventOnCompletion(value, event))) return false;
        WaitForSingleObject(event, static_cast<DWORD>(deadline - now));
    }
    return true;
}

class D3D12Source final : public FrameSource {
public:
    D3D12Source(ID3D12Device* device, ID3D12Fence* fence, D3D12Execute execute)
        : device_(device), fence_(fence), execute_(std::move(execute)) {}

    ~D3D12Source() override {
        // Direct3D 12 does not keep resources alive for the GPU.
        if (WaitForFence(fence_.Get(), event_->handle, lastValue_)) return;
        for (Target& t : targets_) {  // still in use: leaking is safer than a removed device
            t.texture.Detach();
            t.allocator.Detach();
            t.list.Detach();
        }
    }

    LUID Adapter() const override { return device_->GetAdapterLuid(); }

    bool Open(H264Encoder& encoder) override {
        for (int i = 0; i < H264Encoder::kSlotCount; i++) {
            Target& t = targets_[i];
            if (FAILED(device_->OpenSharedHandle(encoder.SlotHandle(i), IID_PPV_ARGS(&t.texture))) ||
                FAILED(device_->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&t.allocator))) ||
                FAILED(device_->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, t.allocator.Get(), nullptr,
                                                  IID_PPV_ARGS(&t.list))))
                return false;
            t.list->Close();
        }
        return true;
    }

    bool Copy(int slot, void* texture, std::function<bool()>& wait) override {
        Target& t = targets_[slot];
        // The slot was released by the encoder, so its previous copy has completed on the GPU.
        if (FAILED(t.allocator->Reset()) || FAILED(t.list->Reset(t.allocator.Get(), nullptr))) return false;
        auto* source = static_cast<ID3D12Resource*>(texture);
        // The shared texture is promoted from COMMON to COPY_DEST and decays back afterwards.
        D3D12_TEXTURE_COPY_LOCATION to{t.texture.Get(), D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX, {}};
        D3D12_TEXTURE_COPY_LOCATION from{source, D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX, {}};
        t.list->CopyTextureRegion(&to, 0, 0, 0, &from, nullptr);
        if (FAILED(t.list->Close())) return false;
        const UINT64 value = lastValue_ = execute_(t.list.Get(), source);
        wait = [fence = fence_, event = event_, value] { return WaitForFence(fence.Get(), event->handle, value); };
        return true;
    }

private:
    struct Target {
        ComPtr<ID3D12Resource> texture;
        ComPtr<ID3D12CommandAllocator> allocator;
        ComPtr<ID3D12GraphicsCommandList> list;
    };
    ComPtr<ID3D12Device> device_;
    ComPtr<ID3D12Fence> fence_;
    D3D12Execute execute_;
    UINT64 lastValue_ = 0;
    std::shared_ptr<Event> event_ = std::make_shared<Event>();
    Target targets_[H264Encoder::kSlotCount];
};

class D3D11Source final : public FrameSource {
public:
    explicit D3D11Source(ID3D11Device* device) : device_(device) {}

    LUID Adapter() const override {
        ComPtr<IDXGIDevice> dxgi;
        ComPtr<IDXGIAdapter> adapter;
        DXGI_ADAPTER_DESC desc{};
        if (SUCCEEDED(device_.As(&dxgi)) && SUCCEEDED(dxgi->GetAdapter(&adapter))) adapter->GetDesc(&desc);
        return desc.AdapterLuid;
    }

    bool Open(H264Encoder& encoder) override {
        ComPtr<ID3D11Device5> device5;
        ComPtr<ID3D11DeviceContext> context;
        device_->GetImmediateContext(&context);
        if (FAILED(device_.As(&device5)) || FAILED(context.As(&context_)) ||
            FAILED(device5->CreateFence(0, D3D11_FENCE_FLAG_NONE, IID_PPV_ARGS(&fence_))))
            return false;
        for (int i = 0; i < H264Encoder::kSlotCount; i++)
            if (FAILED(device5->OpenSharedResource1(encoder.SlotHandle(i), IID_PPV_ARGS(&targets_[i])))) return false;
        return true;
    }

    bool Copy(int slot, void* texture, std::function<bool()>& wait) override {
        ComPtr<ID3D11Texture2D> source;
        if (FAILED(static_cast<IUnknown*>(texture)->QueryInterface(IID_PPV_ARGS(&source)))) return false;
        context_->CopySubresourceRegion(targets_[slot].Get(), 0, 0, 0, 0, source.Get(), 0, nullptr);
        const UINT64 value = ++value_;
        if (FAILED(context_->Signal(fence_.Get(), value))) return false;
        context_->Flush();
        wait = [fence = fence_, event = event_, value] { return WaitForFence(fence.Get(), event->handle, value); };
        return true;
    }

private:
    ComPtr<ID3D11Device> device_;
    ComPtr<ID3D11DeviceContext4> context_;
    ComPtr<ID3D11Fence> fence_;
    UINT64 value_ = 0;
    std::shared_ptr<Event> event_ = std::make_shared<Event>();
    ComPtr<ID3D11Texture2D> targets_[H264Encoder::kSlotCount];
};

}  // namespace

std::unique_ptr<FrameSource> CreateD3D12Source(ID3D12Device* device, ID3D12Fence* fence, D3D12Execute execute) {
    return std::make_unique<D3D12Source>(device, fence, std::move(execute));
}

std::unique_ptr<FrameSource> CreateD3D11Source(ID3D11Device* device) {
    return std::make_unique<D3D11Source>(device);
}

}  // namespace remote
