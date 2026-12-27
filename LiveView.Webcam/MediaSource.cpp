#include "MediaSource.h"
#include <algorithm>

using Microsoft::WRL::ComPtr;
using Microsoft::WRL::MakeAndInitialize;

#define RETURN_IF_FAILED(expression) do { const HRESULT result_ = (expression); if (FAILED(result_)) { return result_; } } while (false)

namespace
{
    constexpr UINT32 Width = FrameReader::Width;
    constexpr UINT32 Height = FrameReader::Height;
    constexpr DWORD SampleCount = 10;
    constexpr LONGLONG FrameDuration = 10 * 1000 * 1000 / MediaStream::FramesPerSecond;

    // More requests than this are not waiting in a working pipeline.
    constexpr size_t MaxRequests = 256;

    HRESULT CreateVideoType(REFGUID subtype, UINT32 stride, UINT32 size, IMFMediaType** result)
    {
        ComPtr<IMFMediaType> type;
        RETURN_IF_FAILED(MFCreateMediaType(&type));
        RETURN_IF_FAILED(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
        RETURN_IF_FAILED(type->SetGUID(MF_MT_SUBTYPE, subtype));
        RETURN_IF_FAILED(type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive));
        RETURN_IF_FAILED(type->SetUINT32(MF_MT_ALL_SAMPLES_INDEPENDENT, TRUE));
        RETURN_IF_FAILED(type->SetUINT32(MF_MT_FIXED_SIZE_SAMPLES, TRUE));
        RETURN_IF_FAILED(type->SetUINT32(MF_MT_DEFAULT_STRIDE, stride));
        RETURN_IF_FAILED(type->SetUINT32(MF_MT_SAMPLE_SIZE, size));
        RETURN_IF_FAILED(type->SetUINT32(MF_MT_AVG_BITRATE, size * 8 * MediaStream::FramesPerSecond));
        RETURN_IF_FAILED(MFSetAttributeSize(type.Get(), MF_MT_FRAME_SIZE, Width, Height));
        RETURN_IF_FAILED(MFSetAttributeRatio(type.Get(), MF_MT_FRAME_RATE, MediaStream::FramesPerSecond, 1));
        RETURN_IF_FAILED(MFSetAttributeRatio(type.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
        if (subtype == MFVideoFormat_NV12)
        {
            RETURN_IF_FAILED(type->SetUINT32(MF_MT_YUV_MATRIX, MFVideoTransferMatrix_BT709));
            RETURN_IF_FAILED(type->SetUINT32(MF_MT_VIDEO_PRIMARIES, MFVideoPrimaries_BT709));
            RETURN_IF_FAILED(type->SetUINT32(MF_MT_TRANSFER_FUNCTION, MFVideoTransFunc_709));
            RETURN_IF_FAILED(type->SetUINT32(MF_MT_VIDEO_NOMINAL_RANGE, MFNominalRange_16_235));
        }
        *result = type.Detach();
        return S_OK;
    }

    // BT.709, 16..235, in 1/65536 units. The color of a 2 x 2 block is the average of its pixels.
    void ConvertToNv12(const std::vector<BYTE>& picture, std::vector<BYTE>& nv12)
    {
        nv12.resize(static_cast<size_t>(Width) * Height * 3 / 2);
        for (UINT32 y = 0; y < Height; y++)
        {
            const BYTE* source = picture.data() + static_cast<size_t>(y) * Width * 4;
            BYTE* target = nv12.data() + static_cast<size_t>(y) * Width;
            for (UINT32 x = 0; x < Width; x++, source += 4)
            {
                target[x] = static_cast<BYTE>((4064 * source[0] + 40254 * source[1] + 11966 * source[2] + (16 << 16) + (1 << 15)) >> 16);
            }
        }
        for (UINT32 y = 0; y < Height; y += 2)
        {
            const BYTE* first = picture.data() + static_cast<size_t>(y) * Width * 4;
            const BYTE* second = first + static_cast<size_t>(Width) * 4;
            BYTE* target = nv12.data() + static_cast<size_t>(Width) * Height + static_cast<size_t>(y / 2) * Width;
            for (UINT32 x = 0; x < Width; x += 2, first += 8, second += 8)
            {
                const int blue = first[0] + first[4] + second[0] + second[4];
                const int green = first[1] + first[5] + second[1] + second[5];
                const int red = first[2] + first[6] + second[2] + second[6];
                target[x] = static_cast<BYTE>((28784 * blue - 22189 * green - 6595 * red + (128 << 18) + (1 << 17)) >> 18);
                target[x + 1] = static_cast<BYTE>((-2639 * blue - 26145 * green + 28784 * red + (128 << 18) + (1 << 17)) >> 18);
            }
        }
    }

    void CopyRows(const BYTE* source, size_t rowSize, UINT32 rows, BYTE* target, LONG pitch)
    {
        for (UINT32 row = 0; row < rows; row++)
        {
            memcpy(target + static_cast<ptrdiff_t>(row) * pitch, source + row * rowSize, rowSize);
        }
    }
}

// ---------------------------------------------------------------- MediaStream

HRESULT MediaStream::RuntimeClassInitialize(MediaSource* source, const std::wstring& pipeName)
{
    source_ = source;
    pipeName_ = pipeName;
    requested_ = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    stop_ = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (!requested_ || !stop_)
    {
        return HRESULT_FROM_WIN32(GetLastError());
    }

    RETURN_IF_FAILED(MFCreateEventQueue(&events_));
    RETURN_IF_FAILED(MFCreateAttributes(&attributes_, 4));
    RETURN_IF_FAILED(attributes_->SetGUID(MF_DEVICESTREAM_STREAM_CATEGORY, PINNAME_VIDEO_CAPTURE));
    RETURN_IF_FAILED(attributes_->SetUINT32(MF_DEVICESTREAM_STREAM_ID, Id));
    RETURN_IF_FAILED(attributes_->SetUINT32(MF_DEVICESTREAM_FRAMESERVER_SHARED, 1));
    RETURN_IF_FAILED(attributes_->SetUINT32(MF_DEVICESTREAM_ATTRIBUTE_FRAMESOURCE_TYPES, MFFrameSourceTypes_Color));

    ComPtr<IMFMediaType> nv12;
    ComPtr<IMFMediaType> rgb32;
    RETURN_IF_FAILED(CreateVideoType(MFVideoFormat_NV12, Width, Width * Height * 3 / 2, &nv12));
    RETURN_IF_FAILED(CreateVideoType(MFVideoFormat_RGB32, Width * 4, Width * Height * 4, &rgb32));
    IMFMediaType* types[] = { nv12.Get(), rgb32.Get() };
    RETURN_IF_FAILED(MFCreateStreamDescriptor(Id, ARRAYSIZE(types), types, &descriptor_));
    RETURN_IF_FAILED(attributes_->CopyAllItems(descriptor_.Get()));

    ComPtr<IMFMediaTypeHandler> handler;
    RETURN_IF_FAILED(descriptor_->GetMediaTypeHandler(&handler));
    return handler->SetCurrentMediaType(nv12.Get());
}

MediaStream::~MediaStream()
{
    Shutdown();
    if (requested_)
    {
        CloseHandle(requested_);
    }
    if (stop_)
    {
        CloseHandle(stop_);
    }
}

HRESULT MediaStream::Start(IMFMediaType* type)
{
    std::lock_guard<std::mutex> lock(stateMutex_);
    return StartLocked(type);
}

HRESULT MediaStream::StartLocked(IMFMediaType* type)
{
    if (!source_)
    {
        return MF_E_SHUTDOWN;
    }

    GUID subtype = {};
    RETURN_IF_FAILED(type->GetGUID(MF_MT_SUBTYPE, &subtype));
    if (subtype != MFVideoFormat_NV12 && subtype != MFVideoFormat_RGB32)
    {
        return MF_E_INVALIDMEDIATYPE;
    }

    StopThread();
    if (!allocator_)
    {
        // The Frame Server gives one, a program that uses the source directly may not.
        RETURN_IF_FAILED(MFCreateVideoSampleAllocatorEx(IID_PPV_ARGS(&allocator_)));
        if (d3dManager_)
        {
            RETURN_IF_FAILED(allocator_->SetDirectXManager(d3dManager_.Get()));
        }
    }
    allocator_->UninitializeSampleAllocator();
    RETURN_IF_FAILED(allocator_->InitializeSampleAllocator(SampleCount, type));

    isNv12_ = subtype == MFVideoFormat_NV12;
    pictureVersion_ = 0;
    try
    {
        ResetEvent(stop_);
        ResetEvent(requested_);
        reader_ = std::make_unique<FrameReader>(pipeName_);
        {
            std::lock_guard<std::mutex> requestsLock(requestsMutex_);
            accepting_ = true;
        }
        thread_ = std::thread([this] { DeliverSamples(); });
    }
    catch (const std::exception&)
    {
        StopThread();
        return E_OUTOFMEMORY;
    }

    state_ = MF_STREAM_STATE_RUNNING;
    return events_->QueueEventParamVar(MEStreamStarted, GUID_NULL, S_OK, nullptr);
}

HRESULT MediaStream::Stop()
{
    std::lock_guard<std::mutex> lock(stateMutex_);
    return StopLocked();
}

HRESULT MediaStream::StopLocked()
{
    if (!source_)
    {
        return MF_E_SHUTDOWN;
    }
    if (state_ == MF_STREAM_STATE_STOPPED)
    {
        return S_OK;
    }

    StopThread();
    allocator_->UninitializeSampleAllocator();
    state_ = MF_STREAM_STATE_STOPPED;
    return events_->QueueEventParamVar(MEStreamStopped, GUID_NULL, S_OK, nullptr);
}

void MediaStream::StopThread()
{
    {
        std::lock_guard<std::mutex> lock(requestsMutex_);
        accepting_ = false;
    }
    if (thread_.joinable())
    {
        SetEvent(stop_);
        thread_.join();
    }
    requests_.clear();
    reader_.reset();
}

void MediaStream::Shutdown()
{
    std::lock_guard<std::mutex> lock(stateMutex_);
    StopThread();
    source_ = nullptr;
    state_ = MF_STREAM_STATE_STOPPED;
    if (allocator_)
    {
        allocator_->UninitializeSampleAllocator();
        allocator_.Reset();
    }
    d3dManager_.Reset();
    if (events_)
    {
        events_->Shutdown();
    }
}

HRESULT MediaStream::SetAllocator(IUnknown* allocator)
{
    std::lock_guard<std::mutex> lock(stateMutex_);
    if (!source_)
    {
        return MF_E_SHUTDOWN;
    }
    if (state_ != MF_STREAM_STATE_STOPPED)
    {
        return MF_E_INVALIDREQUEST;
    }

    allocator_.Reset();
    if (!allocator)
    {
        return S_OK;
    }
    RETURN_IF_FAILED(allocator->QueryInterface(IID_PPV_ARGS(&allocator_)));
    return d3dManager_ ? allocator_->SetDirectXManager(d3dManager_.Get()) : S_OK;
}

HRESULT MediaStream::SetD3DManager(IUnknown* manager)
{
    std::lock_guard<std::mutex> lock(stateMutex_);
    if (!source_)
    {
        return MF_E_SHUTDOWN;
    }

    d3dManager_ = manager;
    return allocator_ && state_ == MF_STREAM_STATE_STOPPED ? allocator_->SetDirectXManager(manager) : S_OK;
}

// Gives the newest picture for every request, at most FramesPerSecond times in a second: the pictures of the agent come slower than that, but the
// applications expect the frame rate of the media type. Windows asks for the next sample as soon as it got one.
void MediaStream::DeliverSamples()
{
    const HANDLE timer = CreateWaitableTimerExW(nullptr, nullptr, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, TIMER_ALL_ACCESS);
    LONGLONG next = 0;
    const HANDLE requested[] = { stop_, requested_ };
    const HANDLE elapsed[] = { stop_, timer };
    while (timer && WaitForMultipleObjects(ARRAYSIZE(requested), requested, FALSE, INFINITE) == WAIT_OBJECT_0 + 1)
    {
        const LONGLONG wait = next - MFGetSystemTime();
        if (wait > 0)
        {
            LARGE_INTEGER due;
            due.QuadPart = -(std::min)(wait, FrameDuration);
            SetWaitableTimer(timer, &due, 0, nullptr, nullptr, FALSE);
            if (WaitForMultipleObjects(ARRAYSIZE(elapsed), elapsed, FALSE, INFINITE) != WAIT_OBJECT_0 + 1)
            {
                break;
            }
        }
        const LONGLONG now = MFGetSystemTime();
        next = (now - next > FrameDuration ? now : next) + FrameDuration;

        ComPtr<IUnknown> token;
        {
            std::lock_guard<std::mutex> lock(requestsMutex_);
            token = requests_.front();
        }
        const HRESULT hr = DeliverSample(token.Get());
        if (hr == MF_E_SAMPLEALLOCATOR_EMPTY)
        {
            // Every sample is in use: the request is answered later.
            continue;
        }

        std::lock_guard<std::mutex> lock(requestsMutex_);
        requests_.pop_front();
        if (requests_.empty())
        {
            ResetEvent(requested_);
        }
        if (FAILED(hr))
        {
            accepting_ = false;
            events_->QueueEventParamVar(MEError, GUID_NULL, hr, nullptr);
            break;
        }
    }
    if (timer)
    {
        CloseHandle(timer);
    }
}

HRESULT MediaStream::DeliverSample(IUnknown* token)
{
    ComPtr<IMFSample> sample;
    RETURN_IF_FAILED(allocator_->AllocateSample(&sample));
    RETURN_IF_FAILED(FillSample(sample.Get()));
    RETURN_IF_FAILED(sample->SetSampleTime(MFGetSystemTime()));
    RETURN_IF_FAILED(sample->SetSampleDuration(FrameDuration));
    if (token)
    {
        RETURN_IF_FAILED(sample->SetUnknown(MFSampleExtension_Token, token));
    }
    return events_->QueueEventParamUnk(MEMediaSample, GUID_NULL, S_OK, sample.Get());
}

HRESULT MediaStream::FillSample(IMFSample* sample)
{
    try
    {
        if (reader_->GetPicture(picture_, pictureVersion_) && isNv12_)
        {
            ConvertToNv12(picture_, nv12_);
        }
    }
    catch (const std::bad_alloc&)
    {
        return E_OUTOFMEMORY;
    }

    ComPtr<IMFMediaBuffer> buffer;
    ComPtr<IMF2DBuffer2> buffer2D;
    RETURN_IF_FAILED(sample->GetBufferByIndex(0, &buffer));
    RETURN_IF_FAILED(buffer.As(&buffer2D));

    BYTE* firstRow = nullptr;
    BYTE* start = nullptr;
    LONG pitch = 0;
    DWORD length = 0;
    RETURN_IF_FAILED(buffer2D->Lock2DSize(MF2DBuffer_LockFlags_Write, &firstRow, &pitch, &start, &length));
    if (isNv12_)
    {
        CopyRows(nv12_.data(), Width, Height * 3 / 2, firstRow, pitch);
    }
    else
    {
        CopyRows(picture_.data(), static_cast<size_t>(Width) * 4, Height, firstRow, pitch);
    }
    RETURN_IF_FAILED(buffer2D->Unlock2D());

    DWORD contiguousLength = 0;
    RETURN_IF_FAILED(buffer2D->GetContiguousLength(&contiguousLength));
    return buffer->SetCurrentLength(contiguousLength);
}

IFACEMETHODIMP MediaStream::BeginGetEvent(IMFAsyncCallback* callback, IUnknown* state) { return events_->BeginGetEvent(callback, state); }
IFACEMETHODIMP MediaStream::EndGetEvent(IMFAsyncResult* result, IMFMediaEvent** event) { return events_->EndGetEvent(result, event); }
IFACEMETHODIMP MediaStream::GetEvent(DWORD flags, IMFMediaEvent** event) { return events_->GetEvent(flags, event); }
IFACEMETHODIMP MediaStream::QueueEvent(MediaEventType type, REFGUID extendedType, HRESULT status, const PROPVARIANT* value)
{
    return events_->QueueEventParamVar(type, extendedType, status, value);
}

IFACEMETHODIMP MediaStream::GetMediaSource(IMFMediaSource** source)
{
    if (!source)
    {
        return E_POINTER;
    }
    *source = nullptr;
    std::lock_guard<std::mutex> lock(stateMutex_);
    return source_ ? source_->QueryInterface(IID_PPV_ARGS(source)) : MF_E_SHUTDOWN;
}

IFACEMETHODIMP MediaStream::GetStreamDescriptor(IMFStreamDescriptor** descriptor)
{
    if (!descriptor)
    {
        return E_POINTER;
    }
    *descriptor = nullptr;
    std::lock_guard<std::mutex> lock(stateMutex_);
    return source_ ? descriptor_.CopyTo(descriptor) : MF_E_SHUTDOWN;
}

IFACEMETHODIMP MediaStream::RequestSample(IUnknown* token)
{
    std::lock_guard<std::mutex> lock(requestsMutex_);
    if (!accepting_ || requests_.size() >= MaxRequests)
    {
        return MF_E_INVALIDREQUEST;
    }
    try
    {
        requests_.emplace_back(token);
    }
    catch (const std::bad_alloc&)
    {
        return E_OUTOFMEMORY;
    }
    SetEvent(requested_);
    return S_OK;
}

IFACEMETHODIMP MediaStream::SetStreamState(MF_STREAM_STATE state)
{
    std::lock_guard<std::mutex> lock(stateMutex_);
    if (!source_)
    {
        return MF_E_SHUTDOWN;
    }
    if (state == state_)
    {
        return S_OK;
    }

    switch (state)
    {
    case MF_STREAM_STATE_RUNNING:
    {
        ComPtr<IMFMediaTypeHandler> handler;
        ComPtr<IMFMediaType> type;
        RETURN_IF_FAILED(descriptor_->GetMediaTypeHandler(&handler));
        RETURN_IF_FAILED(handler->GetCurrentMediaType(&type));
        return StartLocked(type.Get());
    }
    case MF_STREAM_STATE_PAUSED:
        if (state_ != MF_STREAM_STATE_RUNNING)
        {
            return MF_E_INVALID_STATE_TRANSITION;
        }
        StopThread();
        state_ = MF_STREAM_STATE_PAUSED;
        return S_OK;
    case MF_STREAM_STATE_STOPPED:
        return StopLocked();
    default:
        return E_INVALIDARG;
    }
}

IFACEMETHODIMP MediaStream::GetStreamState(MF_STREAM_STATE* state)
{
    if (!state)
    {
        return E_POINTER;
    }
    std::lock_guard<std::mutex> lock(stateMutex_);
    *state = state_;
    return source_ ? S_OK : MF_E_SHUTDOWN;
}

// There is nothing to control on this camera.
IFACEMETHODIMP MediaStream::KsProperty(PKSPROPERTY, ULONG, LPVOID, ULONG, ULONG*) { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
IFACEMETHODIMP MediaStream::KsMethod(PKSMETHOD, ULONG, LPVOID, ULONG, ULONG*) { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
IFACEMETHODIMP MediaStream::KsEvent(PKSEVENT, ULONG, LPVOID, ULONG, ULONG*) { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }

// ---------------------------------------------------------------- MediaSource

HRESULT MediaSource::RuntimeClassInitialize(IMFAttributes* activatorAttributes)
{
    RETURN_IF_FAILED(MFCreateEventQueue(&events_));
    RETURN_IF_FAILED(MFCreateAttributes(&attributes_, 4));
    RETURN_IF_FAILED(activatorAttributes->CopyAllItems(attributes_.Get()));

    ComPtr<IMFSensorProfileCollection> profiles;
    ComPtr<IMFSensorProfile> profile;
    RETURN_IF_FAILED(MFCreateSensorProfileCollection(&profiles));
    RETURN_IF_FAILED(MFCreateSensorProfile(KSCAMERAPROFILE_Legacy, 0, nullptr, &profile));
    RETURN_IF_FAILED(profile->AddProfileFilter(MediaStream::Id, L"((RES==;FRT<=30,1;SUT==))"));
    RETURN_IF_FAILED(profiles->AddProfile(profile.Get()));
    RETURN_IF_FAILED(attributes_->SetUnknown(MF_DEVICEMFT_SENSORPROFILE_COLLECTION, profiles.Get()));

    // Without a pipe the picture is black: Windows creates the source without the attributes too, to ask for its formats.
    std::wstring pipeName;
    UINT32 length = 0;
    if (SUCCEEDED(attributes_->GetStringLength(WebcamPipeName, &length)) && length < MAX_PATH)
    {
        wchar_t text[MAX_PATH] = {};
        RETURN_IF_FAILED(attributes_->GetString(WebcamPipeName, text, ARRAYSIZE(text), nullptr));
        pipeName = text;
    }

    RETURN_IF_FAILED(MakeAndInitialize<MediaStream>(&stream_, this, pipeName));
    IMFStreamDescriptor* descriptors[] = { stream_->Descriptor() };
    RETURN_IF_FAILED(MFCreatePresentationDescriptor(ARRAYSIZE(descriptors), descriptors, &descriptor_));
    return descriptor_->SelectStream(0);
}

MediaSource::~MediaSource()
{
    Shutdown();
}

IFACEMETHODIMP MediaSource::BeginGetEvent(IMFAsyncCallback* callback, IUnknown* state) { return events_->BeginGetEvent(callback, state); }
IFACEMETHODIMP MediaSource::EndGetEvent(IMFAsyncResult* result, IMFMediaEvent** event) { return events_->EndGetEvent(result, event); }
IFACEMETHODIMP MediaSource::GetEvent(DWORD flags, IMFMediaEvent** event) { return events_->GetEvent(flags, event); }
IFACEMETHODIMP MediaSource::QueueEvent(MediaEventType type, REFGUID extendedType, HRESULT status, const PROPVARIANT* value)
{
    return events_->QueueEventParamVar(type, extendedType, status, value);
}

IFACEMETHODIMP MediaSource::GetCharacteristics(DWORD* characteristics)
{
    if (!characteristics)
    {
        return E_POINTER;
    }
    std::lock_guard<std::mutex> lock(mutex_);
    *characteristics = MFMEDIASOURCE_IS_LIVE;
    return shutdown_ ? MF_E_SHUTDOWN : S_OK;
}

IFACEMETHODIMP MediaSource::CreatePresentationDescriptor(IMFPresentationDescriptor** descriptor)
{
    if (!descriptor)
    {
        return E_POINTER;
    }
    *descriptor = nullptr;
    std::lock_guard<std::mutex> lock(mutex_);
    return shutdown_ ? MF_E_SHUTDOWN : descriptor_->Clone(descriptor);
}

IFACEMETHODIMP MediaSource::Start(IMFPresentationDescriptor* descriptor, const GUID* timeFormat, const PROPVARIANT* position)
{
    if (!descriptor || !position)
    {
        return E_INVALIDARG;
    }
    if (timeFormat && *timeFormat != GUID_NULL)
    {
        return MF_E_UNSUPPORTED_TIME_FORMAT;
    }

    std::lock_guard<std::mutex> lock(mutex_);
    if (shutdown_)
    {
        return MF_E_SHUTDOWN;
    }

    BOOL selected = FALSE;
    ComPtr<IMFStreamDescriptor> streamDescriptor;
    RETURN_IF_FAILED(descriptor->GetStreamDescriptorByIndex(0, &selected, &streamDescriptor));
    DWORD id = 0;
    RETURN_IF_FAILED(streamDescriptor->GetStreamIdentifier(&id));
    if (id != MediaStream::Id)
    {
        return MF_E_INVALIDSTREAMNUMBER;
    }

    if (selected)
    {
        ComPtr<IMFMediaTypeHandler> handler;
        ComPtr<IMFMediaType> type;
        RETURN_IF_FAILED(streamDescriptor->GetMediaTypeHandler(&handler));
        RETURN_IF_FAILED(handler->GetCurrentMediaType(&type));

        // SetStreamState uses the media type of the own descriptor.
        ComPtr<IMFMediaTypeHandler> ownHandler;
        RETURN_IF_FAILED(stream_->Descriptor()->GetMediaTypeHandler(&ownHandler));
        RETURN_IF_FAILED(ownHandler->SetCurrentMediaType(type.Get()));

        ComPtr<IUnknown> stream;
        RETURN_IF_FAILED(stream_.As(&stream));
        RETURN_IF_FAILED(events_->QueueEventParamUnk(streamWasSelected_ ? MEUpdatedStream : MENewStream, GUID_NULL, S_OK, stream.Get()));
        streamWasSelected_ = true;
        RETURN_IF_FAILED(stream_->Start(type.Get()));
    }
    else
    {
        RETURN_IF_FAILED(stream_->Stop());
    }

    PROPVARIANT time;
    PropVariantInit(&time);
    time.vt = VT_I8;
    time.hVal.QuadPart = MFGetSystemTime();
    return events_->QueueEventParamVar(MESourceStarted, GUID_NULL, S_OK, &time);
}

IFACEMETHODIMP MediaSource::Stop()
{
    std::lock_guard<std::mutex> lock(mutex_);
    if (shutdown_)
    {
        return MF_E_SHUTDOWN;
    }
    RETURN_IF_FAILED(stream_->Stop());
    return events_->QueueEventParamVar(MESourceStopped, GUID_NULL, S_OK, nullptr);
}

IFACEMETHODIMP MediaSource::Pause()
{
    return MF_E_INVALID_STATE_TRANSITION;
}

IFACEMETHODIMP MediaSource::Shutdown()
{
    std::lock_guard<std::mutex> lock(mutex_);
    if (shutdown_)
    {
        return MF_E_SHUTDOWN;
    }
    shutdown_ = true;
    if (stream_)
    {
        stream_->Shutdown();
    }
    if (events_)
    {
        events_->Shutdown();
    }
    return S_OK;
}

IFACEMETHODIMP MediaSource::GetSourceAttributes(IMFAttributes** attributes)
{
    if (!attributes)
    {
        return E_POINTER;
    }
    *attributes = nullptr;
    std::lock_guard<std::mutex> lock(mutex_);
    return shutdown_ ? MF_E_SHUTDOWN : attributes_.CopyTo(attributes);
}

IFACEMETHODIMP MediaSource::GetStreamAttributes(DWORD streamId, IMFAttributes** attributes)
{
    if (!attributes)
    {
        return E_POINTER;
    }
    *attributes = nullptr;
    if (streamId != MediaStream::Id)
    {
        return MF_E_INVALIDSTREAMNUMBER;
    }
    std::lock_guard<std::mutex> lock(mutex_);
    if (shutdown_)
    {
        return MF_E_SHUTDOWN;
    }
    *attributes = stream_->Attributes();
    (*attributes)->AddRef();
    return S_OK;
}

IFACEMETHODIMP MediaSource::SetD3DManager(IUnknown* manager)
{
    std::lock_guard<std::mutex> lock(mutex_);
    return shutdown_ ? MF_E_SHUTDOWN : stream_->SetD3DManager(manager);
}

IFACEMETHODIMP MediaSource::GetService(REFGUID, REFIID, LPVOID* object)
{
    if (!object)
    {
        return E_POINTER;
    }
    *object = nullptr;
    return MF_E_UNSUPPORTED_SERVICE;
}

IFACEMETHODIMP MediaSource::SetDefaultAllocator(DWORD streamId, IUnknown* allocator)
{
    if (streamId != MediaStream::Id)
    {
        return MF_E_INVALIDSTREAMNUMBER;
    }
    std::lock_guard<std::mutex> lock(mutex_);
    return shutdown_ ? MF_E_SHUTDOWN : stream_->SetAllocator(allocator);
}

IFACEMETHODIMP MediaSource::GetAllocatorUsage(DWORD streamId, DWORD* inputStreamId, MFSampleAllocatorUsage* usage)
{
    if (!inputStreamId || !usage)
    {
        return E_POINTER;
    }
    if (streamId != MediaStream::Id)
    {
        return MF_E_INVALIDSTREAMNUMBER;
    }
    *inputStreamId = streamId;
    *usage = MFSampleAllocatorUsage_UsesProvidedAllocator;
    return S_OK;
}

IFACEMETHODIMP MediaSource::KsProperty(PKSPROPERTY, ULONG, LPVOID, ULONG, ULONG*) { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
IFACEMETHODIMP MediaSource::KsMethod(PKSMETHOD, ULONG, LPVOID, ULONG, ULONG*) { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
IFACEMETHODIMP MediaSource::KsEvent(PKSEVENT, ULONG, LPVOID, ULONG, ULONG*) { return HRESULT_FROM_WIN32(ERROR_SET_NOT_FOUND); }
