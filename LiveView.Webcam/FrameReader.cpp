#include "FrameReader.h"
#include <objbase.h>
#include <wincodec.h>
#include <wrl/client.h>
#include <algorithm>
#include <new>

using Microsoft::WRL::ComPtr;

namespace
{
    constexpr UINT32 MaxImageSize = 64 * 1024 * 1024;
    constexpr UINT MaxImageSide = 32768;
    constexpr DWORD ReconnectDelay = 500;
    constexpr size_t PictureSize = static_cast<size_t>(FrameReader::Width) * FrameReader::Height * 4;
}

FrameReader::FrameReader(std::wstring pipeName)
    : pipeName_(std::move(pipeName)),
      stop_(CreateEventW(nullptr, TRUE, FALSE, nullptr)),
      readCompleted_(CreateEventW(nullptr, TRUE, FALSE, nullptr)),
      picture_(PictureSize)
{
    if (stop_ && readCompleted_ && pipeName_.compare(0, ARRAYSIZE(PipePrefix) - 1, PipePrefix) == 0)
    {
        thread_ = std::thread([this] { Run(); });
    }
}

FrameReader::~FrameReader()
{
    if (thread_.joinable())
    {
        SetEvent(stop_);
        thread_.join();
    }
    if (stop_)
    {
        CloseHandle(stop_);
    }
    if (readCompleted_)
    {
        CloseHandle(readCompleted_);
    }
}

bool FrameReader::GetPicture(std::vector<BYTE>& picture, UINT64& version)
{
    std::lock_guard<std::mutex> lock(mutex_);
    if (version == version_)
    {
        return false;
    }
    picture = picture_;
    version = version_;
    return true;
}

void FrameReader::Publish(std::vector<BYTE>&& picture)
{
    std::lock_guard<std::mutex> lock(mutex_);
    picture_ = std::move(picture);
    version_++;
}

void FrameReader::Run()
{
    const HRESULT initialized = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    do
    {
        // SECURITY_IDENTIFICATION: the owner of the pipe may not act in the name of the service that runs this code.
        const HANDLE pipe = CreateFileW(pipeName_.c_str(), GENERIC_READ, 0, nullptr, OPEN_EXISTING,
            FILE_FLAG_OVERLAPPED | SECURITY_SQOS_PRESENT | SECURITY_IDENTIFICATION, nullptr);
        if (pipe != INVALID_HANDLE_VALUE)
        {
            try
            {
                ReadPictures(pipe);
                Publish(std::vector<BYTE>(PictureSize));
            }
            catch (const std::bad_alloc&)
            {
                // Tried again with the next connection.
            }
            CloseHandle(pipe);
        }
    }
    while (WaitForSingleObject(stop_, ReconnectDelay) == WAIT_TIMEOUT);

    if (SUCCEEDED(initialized))
    {
        CoUninitialize();
    }
}

void FrameReader::ReadPictures(HANDLE pipe)
{
    std::vector<BYTE> jpeg;
    UINT32 size;
    while (Read(pipe, &size, sizeof(size)) && size <= MaxImageSize)
    {
        std::vector<BYTE> picture(PictureSize);
        if (size > 0)
        {
            jpeg.resize(size);
            if (!Read(pipe, jpeg.data(), size))
            {
                return;
            }
            if (FAILED(Decode(jpeg, picture)))
            {
                std::fill(picture.begin(), picture.end(), static_cast<BYTE>(0));
            }
        }
        Publish(std::move(picture));
    }
}

bool FrameReader::Read(HANDLE pipe, void* buffer, DWORD size)
{
    auto position = static_cast<BYTE*>(buffer);
    while (size > 0)
    {
        OVERLAPPED overlapped = {};
        overlapped.hEvent = readCompleted_;
        DWORD read = 0;
        if (!ReadFile(pipe, position, size, nullptr, &overlapped) && GetLastError() != ERROR_IO_PENDING)
        {
            return false;
        }

        const HANDLE handles[] = { stop_, readCompleted_ };
        const bool stopped = WaitForMultipleObjects(ARRAYSIZE(handles), handles, FALSE, INFINITE) != WAIT_OBJECT_0 + 1;
        if (stopped)
        {
            CancelIoEx(pipe, &overlapped);
        }

        // Waits for the cancelled read too: until then it may write into the buffer.
        if (!GetOverlappedResult(pipe, &overlapped, &read, TRUE) || stopped || read == 0)
        {
            return false;
        }
        position += read;
        size -= read;
    }
    return true;
}

// The image fills the picture without distortion, with black bars where its shape differs.
HRESULT FrameReader::Decode(std::vector<BYTE>& jpeg, std::vector<BYTE>& picture) const
{
    ComPtr<IWICImagingFactory> factory;
    HRESULT hr = CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&factory));
    if (FAILED(hr))
    {
        return hr;
    }

    // The JPEG decoder of Windows, and not any decoder that is installed on the computer.
    ComPtr<IWICStream> stream;
    ComPtr<IWICBitmapDecoder> decoder;
    ComPtr<IWICBitmapFrameDecode> frame;
    UINT width = 0;
    UINT height = 0;
    if (FAILED(hr = factory->CreateStream(&stream)) ||
        FAILED(hr = stream->InitializeFromMemory(jpeg.data(), static_cast<DWORD>(jpeg.size()))) ||
        FAILED(hr = CoCreateInstance(CLSID_WICJpegDecoder, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&decoder))) ||
        FAILED(hr = decoder->Initialize(stream.Get(), WICDecodeMetadataCacheOnDemand)) ||
        FAILED(hr = decoder->GetFrame(0, &frame)) ||
        FAILED(hr = frame->GetSize(&width, &height)))
    {
        return hr;
    }
    if (width == 0 || height == 0 || width > MaxImageSide || height > MaxImageSide)
    {
        return WINCODEC_ERR_IMAGESIZEOUTOFRANGE;
    }

    const double ratio = (std::min)(static_cast<double>(Width) / width, static_cast<double>(Height) / height);
    const UINT fitWidth = std::clamp(static_cast<UINT>(width * ratio + 0.5), 1u, Width);
    const UINT fitHeight = std::clamp(static_cast<UINT>(height * ratio + 0.5), 1u, Height);

    ComPtr<IWICBitmapSource> source = frame;
    if (fitWidth != width || fitHeight != height)
    {
        ComPtr<IWICBitmapScaler> scaler;
        if (FAILED(hr = factory->CreateBitmapScaler(&scaler)) ||
            FAILED(hr = scaler->Initialize(frame.Get(), fitWidth, fitHeight, WICBitmapInterpolationModeFant)))
        {
            return hr;
        }
        source = scaler;
    }

    ComPtr<IWICFormatConverter> converter;
    if (FAILED(hr = factory->CreateFormatConverter(&converter)) ||
        FAILED(hr = converter->Initialize(source.Get(), GUID_WICPixelFormat32bppBGR, WICBitmapDitherTypeNone, nullptr, 0, WICBitmapPaletteTypeCustom)))
    {
        return hr;
    }

    constexpr UINT stride = Width * 4;
    const size_t offset = static_cast<size_t>((Height - fitHeight) / 2) * stride + static_cast<size_t>((Width - fitWidth) / 2) * 4;
    return converter->CopyPixels(nullptr, stride, static_cast<UINT>(picture.size() - offset), picture.data() + offset);
}
