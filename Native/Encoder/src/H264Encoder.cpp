#include "H264Encoder.h"

#include <dxgi1_6.h>
#include <mferror.h>

#include <chrono>
#include <cstdio>

namespace remote {

int64_t NowUs() {
    static const int64_t frequency = [] {
        LARGE_INTEGER f;
        QueryPerformanceFrequency(&f);
        return f.QuadPart;
    }();
    LARGE_INTEGER c;
    QueryPerformanceCounter(&c);
    return (c.QuadPart / frequency) * 1'000'000 + (c.QuadPart % frequency) * 1'000'000 / frequency;
}

H264Encoder::~H264Encoder() { Stop(); }

void H264Encoder::Fail(const char* what, HRESULT hr) {
    char text[160];
    snprintf(text, sizeof(text), "%s (0x%08lX)", what, static_cast<unsigned long>(hr));
    std::lock_guard lock(mutex_);
    if (error_.empty()) error_ = text;
    packetCv_.notify_all();
}

std::string H264Encoder::Error() const {
    std::lock_guard lock(mutex_);
    return error_;
}

EncoderStats H264Encoder::Stats() const {
    std::lock_guard lock(mutex_);
    return stats_;
}

bool H264Encoder::Start(const EncoderConfig& config, const std::function<bool()>& open) {
    config_ = config;
    HRESULT hr = MFStartup(MF_VERSION, MFSTARTUP_LITE);
    if (FAILED(hr)) return Fail("Media Foundation is not available", hr), false;
    mfStarted_ = true;
    // The source must open the textures before the converter makes its views of them. The other way round, Windows
    // never gives back their graphics memory while the source device lives: 70 MB for each encoder on a large phone.
    const bool started = CreateDevice() && CreateSharedTextures() &&
                         (open() || (Fail("Cannot share textures with the editor", E_FAIL), false)) &&
                         CreateConverter() && CreateTransform();
    if (!started) {
        Stop();
        return false;
    }
    eventThread_ = std::thread([this] { EventLoop(); });
    inputThread_ = std::thread([this] { InputLoop(); });
    return true;
}

bool H264Encoder::CreateDevice() {
    ComPtr<IDXGIFactory4> factory;
    HRESULT hr = CreateDXGIFactory1(IID_PPV_ARGS(&factory));
    if (FAILED(hr)) return Fail("DXGI factory", hr), false;
    ComPtr<IDXGIAdapter> adapter;
    hr = factory->EnumAdapterByLuid(config_.adapter, IID_PPV_ARGS(&adapter));
    if (FAILED(hr)) return Fail("Cannot find the editor's GPU", hr), false;

    const D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0};
    hr = D3D11CreateDevice(adapter.Get(), D3D_DRIVER_TYPE_UNKNOWN, nullptr,
                           D3D11_CREATE_DEVICE_VIDEO_SUPPORT | D3D11_CREATE_DEVICE_BGRA_SUPPORT, levels,
                           ARRAYSIZE(levels), D3D11_SDK_VERSION, &device_, nullptr, &context_);
    if (FAILED(hr)) return Fail("D3D11 video device", hr), false;

    ComPtr<ID3D10Multithread> multithread;
    if (SUCCEEDED(device_.As(&multithread))) multithread->SetMultithreadProtected(TRUE);

    if (FAILED(hr = device_.As(&videoDevice_)) || FAILED(hr = context_.As(&videoContext_)))
        return Fail("D3D11 video interfaces", hr), false;

    UINT token = 0;
    if (FAILED(hr = MFCreateDXGIDeviceManager(&token, &manager_)) ||
        FAILED(hr = manager_->ResetDevice(device_.Get(), token)))
        return Fail("DXGI device manager", hr), false;
    return true;
}

bool H264Encoder::CreateSharedTextures() {
    D3D11_TEXTURE2D_DESC desc{};
    desc.Width = config_.width;
    desc.Height = config_.height;
    desc.MipLevels = desc.ArraySize = 1;
    desc.SampleDesc.Count = 1;
    desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    desc.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
    desc.MiscFlags = D3D11_RESOURCE_MISC_SHARED | D3D11_RESOURCE_MISC_SHARED_NTHANDLE;
    for (Slot& slot : slots_) {
        HRESULT hr = device_->CreateTexture2D(&desc, nullptr, &slot.bgra);
        if (FAILED(hr)) return Fail("Shared frame texture", hr), false;
        ComPtr<IDXGIResource1> resource;
        if (FAILED(hr = slot.bgra.As(&resource)) ||
            FAILED(hr = resource->CreateSharedHandle(
                       nullptr, DXGI_SHARED_RESOURCE_READ | DXGI_SHARED_RESOURCE_WRITE, nullptr, &slot.shared)))
            return Fail("Shared texture handle", hr), false;
    }
    return true;
}

bool H264Encoder::CreateConverter() {
    D3D11_VIDEO_PROCESSOR_CONTENT_DESC content{};
    content.InputFrameFormat = D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE;
    content.InputWidth = content.OutputWidth = config_.width;
    content.InputHeight = content.OutputHeight = config_.height;
    content.InputFrameRate = content.OutputFrameRate = {config_.fps, 1};
    content.Usage = D3D11_VIDEO_USAGE_OPTIMAL_SPEED;
    HRESULT hr = videoDevice_->CreateVideoProcessorEnumerator(&content, &vpEnum_);
    if (FAILED(hr) || FAILED(hr = videoDevice_->CreateVideoProcessor(vpEnum_.Get(), 0, &vp_)))
        return Fail("GPU color converter", hr), false;

    D3D11_VIDEO_PROCESSOR_COLOR_SPACE rgb{};  // full-range RGB
    D3D11_VIDEO_PROCESSOR_COLOR_SPACE yuv{};
    yuv.YCbCr_Matrix = 1;  // BT.709
    yuv.Nominal_Range = D3D11_VIDEO_PROCESSOR_NOMINAL_RANGE_16_235;
    videoContext_->VideoProcessorSetStreamColorSpace(vp_.Get(), 0, &rgb);
    videoContext_->VideoProcessorSetOutputColorSpace(vp_.Get(), &yuv);
    videoContext_->VideoProcessorSetStreamFrameFormat(vp_.Get(), 0, D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE);
    videoContext_->VideoProcessorSetStreamAutoProcessingMode(vp_.Get(), 0, FALSE);

    for (Slot& slot : slots_) {
        D3D11_TEXTURE2D_DESC desc{};
        desc.Width = config_.width;
        desc.Height = config_.height;
        desc.MipLevels = desc.ArraySize = 1;
        desc.SampleDesc.Count = 1;
        desc.Format = DXGI_FORMAT_NV12;
        desc.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_VIDEO_ENCODER;
        if (FAILED(hr = device_->CreateTexture2D(&desc, nullptr, &slot.nv12))) {
            desc.BindFlags = D3D11_BIND_RENDER_TARGET;
            if (FAILED(hr = device_->CreateTexture2D(&desc, nullptr, &slot.nv12)))
                return Fail("NV12 texture", hr), false;
        }

        D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC in{};
        in.ViewDimension = D3D11_VPIV_DIMENSION_TEXTURE2D;
        D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC out{};
        out.ViewDimension = D3D11_VPOV_DIMENSION_TEXTURE2D;
        if (FAILED(hr = videoDevice_->CreateVideoProcessorInputView(slot.bgra.Get(), vpEnum_.Get(), &in,
                                                                    &slot.inputView)) ||
            FAILED(hr = videoDevice_->CreateVideoProcessorOutputView(slot.nv12.Get(), vpEnum_.Get(), &out,
                                                                     &slot.outputView)))
            return Fail("Color converter views", hr), false;
    }
    return true;
}

bool H264Encoder::SetCodecValue(const GUID& key, uint32_t value) {
    VARIANT v;
    VariantInit(&v);
    v.vt = VT_UI4;
    v.ulVal = value;
    return codec_ && SUCCEEDED(codec_->SetValue(&key, &v));
}

bool H264Encoder::SetCodecBool(const GUID& key, bool value) {
    VARIANT v;
    VariantInit(&v);
    v.vt = VT_BOOL;
    v.boolVal = value ? VARIANT_TRUE : VARIANT_FALSE;
    return codec_ && SUCCEEDED(codec_->SetValue(&key, &v));
}

bool H264Encoder::CreateTransform() {
    ComPtr<IMFAttributes> filter;
    MFCreateAttributes(&filter, 1);
    filter->SetBlob(MFT_ENUM_ADAPTER_LUID, reinterpret_cast<const UINT8*>(&config_.adapter), sizeof(LUID));

    MFT_REGISTER_TYPE_INFO output{MFMediaType_Video, MFVideoFormat_H264};
    IMFActivate** activates = nullptr;
    UINT32 count = 0;
    HRESULT hr = MFTEnum2(MFT_CATEGORY_VIDEO_ENCODER, MFT_ENUM_FLAG_HARDWARE | MFT_ENUM_FLAG_SORTANDFILTER, nullptr,
                          &output, filter.Get(), &activates, &count);
    if (FAILED(hr) || count == 0) {
        if (activates) CoTaskMemFree(activates);
        return Fail("This GPU has no hardware H.264 encoder", FAILED(hr) ? hr : MF_E_TOPO_CODEC_NOT_FOUND), false;
    }
    hr = activates[0]->ActivateObject(IID_PPV_ARGS(&transform_));
    wchar_t wide[128] = L"";
    activates[0]->GetString(MFT_FRIENDLY_NAME_Attribute, wide, ARRAYSIZE(wide), nullptr);
    char narrow[256] = "";
    WideCharToMultiByte(CP_UTF8, 0, wide, -1, narrow, sizeof(narrow), nullptr, nullptr);
    name_ = narrow;
    for (UINT32 i = 0; i < count; i++) activates[i]->Release();
    CoTaskMemFree(activates);
    if (FAILED(hr)) return Fail("Cannot open the H.264 encoder", hr), false;

    ComPtr<IMFAttributes> attributes;
    if (SUCCEEDED(transform_->GetAttributes(&attributes))) {
        attributes->SetUINT32(MF_TRANSFORM_ASYNC_UNLOCK, TRUE);
        attributes->SetUINT32(MF_LOW_LATENCY, TRUE);
    }
    if (FAILED(hr = transform_.As(&events_))) return Fail("Encoder is not asynchronous", hr), false;
    if (FAILED(hr = transform_->ProcessMessage(MFT_MESSAGE_SET_D3D_MANAGER,
                                               reinterpret_cast<ULONG_PTR>(manager_.Get()))))
        return Fail("Encoder rejected the GPU device", hr), false;

    transform_.As(&codec_);
    SetCodecBool(CODECAPI_AVLowLatencyMode, true);
    SetCodecValue(CODECAPI_AVEncCommonRateControlMode, eAVEncCommonRateControlMode_CBR);
    SetCodecValue(CODECAPI_AVEncCommonMeanBitRate, config_.bitrate);
    SetCodecValue(CODECAPI_AVEncMPVDefaultBPictureCount, 0);
    // Key frames are produced only on request: at start, after a resize and for recovery.
    SetCodecValue(CODECAPI_AVEncMPVGOPSize, 0x7FFFFFFF);

    auto setCommon = [&](IMFMediaType* type) {
        type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
        MFSetAttributeSize(type, MF_MT_FRAME_SIZE, config_.width, config_.height);
        MFSetAttributeRatio(type, MF_MT_FRAME_RATE, config_.fps, 1);
        MFSetAttributeRatio(type, MF_MT_PIXEL_ASPECT_RATIO, 1, 1);
        type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
        type->SetUINT32(MF_MT_VIDEO_NOMINAL_RANGE, MFNominalRange_16_235);
        type->SetUINT32(MF_MT_YUV_MATRIX, MFVideoTransferMatrix_BT709);
        type->SetUINT32(MF_MT_VIDEO_PRIMARIES, MFVideoPrimaries_BT709);
        type->SetUINT32(MF_MT_TRANSFER_FUNCTION, MFVideoTransFunc_709);
    };

    ComPtr<IMFMediaType> outputType;
    MFCreateMediaType(&outputType);
    setCommon(outputType.Get());
    outputType->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_H264);
    outputType->SetUINT32(MF_MT_AVG_BITRATE, config_.bitrate);
    outputType->SetUINT32(MF_MT_MPEG2_PROFILE, eAVEncH264VProfile_High);
    if (FAILED(hr = transform_->SetOutputType(0, outputType.Get(), 0)))
        return Fail("Encoder rejected this resolution", hr), false;

    ComPtr<IMFMediaType> inputType;
    MFCreateMediaType(&inputType);
    setCommon(inputType.Get());
    inputType->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_NV12);
    if (FAILED(hr = transform_->SetInputType(0, inputType.Get(), 0)))
        return Fail("Encoder rejected NV12 input", hr), false;

    transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0);
    if (FAILED(hr = transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0)))
        return Fail("Encoder did not start", hr), false;
    return true;
}

int H264Encoder::AcquireSlot() {
    std::lock_guard lock(mutex_);
    if (!stopping_ && error_.empty()) {
        for (int i = 0; i < kSlotCount; i++) {
            if (!slots_[i].busy) {
                slots_[i].busy = true;
                return i;
            }
        }
    }
    stats_.dropped++;
    return -1;
}

void H264Encoder::ReleaseSlot(int slot) {
    std::lock_guard lock(mutex_);
    slots_[slot].busy = false;
}

void H264Encoder::Submit(int slot, uint64_t frameId, int64_t submitUs, std::function<bool()> wait) {
    std::lock_guard lock(mutex_);
    jobs_.push_back({slot, frameId, submitUs, std::move(wait)});
    stats_.submitted++;
    inputCv_.notify_one();
}

void H264Encoder::InputLoop() {
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_HIGHEST);
    for (;;) {
        Job job;
        {
            std::unique_lock lock(mutex_);
            inputCv_.wait(lock, [this] { return stopping_ || (!jobs_.empty() && needInput_ > 0); });
            if (stopping_) return;
            job = std::move(jobs_.front());
            jobs_.pop_front();
            needInput_--;
        }
        if (!job.wait() || !Feed(job)) {
            std::lock_guard lock(mutex_);
            slots_[job.slot].busy = false;
            needInput_++;  // the request was not consumed
        }
    }
}

bool H264Encoder::Feed(const Job& job) {
    Slot& slot = slots_[job.slot];
    D3D11_VIDEO_PROCESSOR_STREAM stream{};
    stream.Enable = TRUE;
    stream.pInputSurface = slot.inputView.Get();
    HRESULT hr = videoContext_->VideoProcessorBlt(vp_.Get(), slot.outputView.Get(), 0, 1, &stream);
    if (FAILED(hr)) return Fail("Color conversion", hr), false;

    ComPtr<IMFMediaBuffer> buffer;
    if (FAILED(hr = MFCreateDXGISurfaceBuffer(__uuidof(ID3D11Texture2D), slot.nv12.Get(), 0, FALSE, &buffer)))
        return Fail("Encoder input buffer", hr), false;
    DWORD length = 0;
    ComPtr<IMF2DBuffer> buffer2d;
    if (SUCCEEDED(buffer.As(&buffer2d)) && SUCCEEDED(buffer2d->GetContiguousLength(&length)))
        buffer->SetCurrentLength(length);

    ComPtr<IMFSample> sample;
    MFCreateSample(&sample);
    sample->AddBuffer(buffer.Get());
    sample->SetSampleTime(job.submitUs * 10);
    sample->SetSampleDuration(10'000'000 / config_.fps);

    if (uint32_t bitrate = pendingBitrate_.exchange(0)) SetCodecValue(CODECAPI_AVEncCommonMeanBitRate, bitrate);
    if (keyFrameRequested_.exchange(false)) SetCodecValue(CODECAPI_AVEncVideoForceKeyFrame, 1);

    {
        std::lock_guard lock(mutex_);
        inFlight_.push_back(job);
    }
    hr = transform_->ProcessInput(0, sample.Get(), 0);
    if (FAILED(hr)) {
        {
            std::lock_guard lock(mutex_);
            inFlight_.pop_back();
        }
        return Fail("Encoder input", hr), false;
    }
    return true;
}

void H264Encoder::EventLoop() {
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_HIGHEST);
    for (;;) {
        ComPtr<IMFMediaEvent> event;
        if (FAILED(events_->GetEvent(0, &event))) return;  // shut down
        MediaEventType type = MEUnknown;
        event->GetType(&type);
        if (type == METransformNeedInput) {
            std::lock_guard lock(mutex_);
            needInput_++;
            inputCv_.notify_one();
        } else if (type == METransformHaveOutput) {
            Drain();
        } else if (type == MEError) {
            HRESULT status = E_FAIL;
            event->GetStatus(&status);
            Fail("Encoder stopped", status);
            return;
        }
    }
}

void H264Encoder::Drain() {
    MFT_OUTPUT_DATA_BUFFER output{};
    DWORD status = 0;
    HRESULT hr = transform_->ProcessOutput(0, 1, &output, &status);
    if (output.pEvents) output.pEvents->Release();
    if (hr == MF_E_TRANSFORM_STREAM_CHANGE) {
        ComPtr<IMFMediaType> type;
        if (SUCCEEDED(transform_->GetOutputAvailableType(0, 0, &type))) transform_->SetOutputType(0, type.Get(), 0);
        return;
    }
    if (FAILED(hr) || !output.pSample) return Fail("Encoder output", FAILED(hr) ? hr : E_UNEXPECTED);

    ComPtr<IMFSample> sample;
    sample.Attach(output.pSample);
    Packet packet;
    packet.encodedUs = NowUs();
    UINT32 clean = 0;
    packet.keyFrame = SUCCEEDED(sample->GetUINT32(MFSampleExtension_CleanPoint, &clean)) && clean;
    ComPtr<IMFMediaBuffer> buffer;
    BYTE* data = nullptr;
    DWORD length = 0;
    if (SUCCEEDED(sample->ConvertToContiguousBuffer(&buffer)) && SUCCEEDED(buffer->Lock(&data, nullptr, &length))) {
        packet.data.assign(data, data + length);
        buffer->Unlock();
    }

    std::lock_guard lock(mutex_);
    if (!inFlight_.empty()) {
        packet.frameId = inFlight_.front().frameId;
        packet.submitUs = inFlight_.front().submitUs;
        slots_[inFlight_.front().slot].busy = false;
        inFlight_.pop_front();
    }
    stats_.encoded++;
    packets_.push_back(std::move(packet));
    packetCv_.notify_one();
}

bool H264Encoder::WaitPacket(int timeoutMs, Packet& out) {
    std::unique_lock lock(mutex_);
    packetCv_.wait_for(lock, std::chrono::milliseconds(timeoutMs),
                       [this] { return stopping_ || !packets_.empty() || !error_.empty(); });
    if (packets_.empty()) return false;
    out = std::move(packets_.front());
    packets_.pop_front();
    return true;
}

void H264Encoder::Cancel() {
    std::lock_guard lock(mutex_);
    stopping_ = true;
    inputCv_.notify_all();
    packetCv_.notify_all();
}

void H264Encoder::Stop() {
    Cancel();
    if (inputThread_.joinable()) inputThread_.join();
    if (transform_) {
        transform_->ProcessMessage(MFT_MESSAGE_COMMAND_FLUSH, 0);
        transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_END_STREAMING, 0);
        ComPtr<IMFShutdown> shutdown;  // releases the blocking GetEvent
        if (SUCCEEDED(transform_.As(&shutdown))) shutdown->Shutdown();
    }
    if (eventThread_.joinable()) eventThread_.join();
    codec_.Reset();
    events_.Reset();
    transform_.Reset();
    manager_.Reset();
    for (Slot& slot : slots_) {
        if (slot.shared) CloseHandle(slot.shared);
        slot = Slot{};
    }
    vp_.Reset();
    vpEnum_.Reset();
    videoContext_.Reset();
    videoDevice_.Reset();
    context_.Reset();
    device_.Reset();
    if (mfStarted_) {
        MFShutdown();
        mfStarted_ = false;
    }
}

}  // namespace remote
