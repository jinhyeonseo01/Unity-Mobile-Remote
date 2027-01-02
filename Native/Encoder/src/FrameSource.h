#pragma once
#include "H264Encoder.h"

#include <d3d12.h>

#include <memory>

namespace remote {

// Copies a rendered frame from the application's GPU device into an encoder slot.
class FrameSource {
public:
    virtual ~FrameSource() = default;
    virtual LUID Adapter() const = 0;
    // Opens the encoder's shared textures. Call while the encoder starts, see H264Encoder::Start.
    virtual bool Open(H264Encoder& encoder) = 0;
    // Records and submits the copy. `wait` blocks until the GPU finished it.
    virtual bool Copy(int slot, void* texture, std::function<bool()>& wait) = 0;
};

// Submits a recorded copy and returns the fence value that marks its completion.
using D3D12Execute = std::function<UINT64(ID3D12GraphicsCommandList*, ID3D12Resource* source)>;

std::unique_ptr<FrameSource> CreateD3D12Source(ID3D12Device* device, ID3D12Fence* fence, D3D12Execute execute);
std::unique_ptr<FrameSource> CreateD3D11Source(ID3D11Device* device);

}  // namespace remote
