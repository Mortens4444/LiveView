#pragma once
#include "FrameReader.h"
#include <objbase.h>
#include <cguid.h>
#include <ks.h>
#include <ksmedia.h>
#include <ksproxy.h>
#include <mfapi.h>
#include <mferror.h>
#include <mfidl.h>
#include <wrl.h>
#include <deque>
#include <memory>

// The name of the pipe the pictures come from: an attribute of the virtual camera, which Windows gives to the activator of its media source.
// {5B0D9C0E-7A53-4B0B-9C39-0B7F4F6B2C11}
constexpr GUID WebcamPipeName = { 0x5b0d9c0e, 0x7a53, 0x4b0b, { 0x9c, 0x39, 0x0b, 0x7f, 0x4f, 0x6b, 0x2c, 0x11 } };

class MediaSource;

// The only stream of the camera.
class MediaStream final : public Microsoft::WRL::RuntimeClass<Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>,
    Microsoft::WRL::ChainInterfaces<IMFMediaStream2, IMFMediaStream, IMFMediaEventGenerator>, IKsControl>
{
public:
    static constexpr DWORD Id = 0;
    static constexpr UINT32 FramesPerSecond = 30;

    ~MediaStream() override;
    HRESULT RuntimeClassInitialize(MediaSource* source, const std::wstring& pipeName);

    // Called by the source, one at a time.
    HRESULT Start(IMFMediaType* type);
    HRESULT Stop();
    void Shutdown();
    HRESULT SetAllocator(IUnknown* allocator);
    HRESULT SetD3DManager(IUnknown* manager);
    IMFAttributes* Attributes() const { return attributes_.Get(); }
    IMFStreamDescriptor* Descriptor() const { return descriptor_.Get(); }

    // IMFMediaEventGenerator
    IFACEMETHODIMP BeginGetEvent(IMFAsyncCallback* callback, IUnknown* state) override;
    IFACEMETHODIMP EndGetEvent(IMFAsyncResult* result, IMFMediaEvent** event) override;
    IFACEMETHODIMP GetEvent(DWORD flags, IMFMediaEvent** event) override;
    IFACEMETHODIMP QueueEvent(MediaEventType type, REFGUID extendedType, HRESULT status, const PROPVARIANT* value) override;

    // IMFMediaStream2
    IFACEMETHODIMP GetMediaSource(IMFMediaSource** source) override;
    IFACEMETHODIMP GetStreamDescriptor(IMFStreamDescriptor** descriptor) override;
    IFACEMETHODIMP RequestSample(IUnknown* token) override;
    IFACEMETHODIMP SetStreamState(MF_STREAM_STATE state) override;
    IFACEMETHODIMP GetStreamState(MF_STREAM_STATE* state) override;

    // IKsControl
    IFACEMETHODIMP KsProperty(PKSPROPERTY property, ULONG propertyLength, LPVOID data, ULONG dataLength, ULONG* returned) override;
    IFACEMETHODIMP KsMethod(PKSMETHOD method, ULONG methodLength, LPVOID data, ULONG dataLength, ULONG* returned) override;
    IFACEMETHODIMP KsEvent(PKSEVENT event, ULONG eventLength, LPVOID data, ULONG dataLength, ULONG* returned) override;

private:
    HRESULT StartLocked(IMFMediaType* type);
    HRESULT StopLocked();
    void StopThread();
    void DeliverSamples();
    HRESULT DeliverSample(IUnknown* token);
    HRESULT FillSample(IMFSample* sample);

    // The source and the state; the thread that delivers the samples never takes it, because stopping waits for that thread.
    std::mutex stateMutex_;
    MediaSource* source_ = nullptr;
    MF_STREAM_STATE state_ = MF_STREAM_STATE_STOPPED;
    std::wstring pipeName_;
    Microsoft::WRL::ComPtr<IMFMediaEventQueue> events_;
    Microsoft::WRL::ComPtr<IMFAttributes> attributes_;
    Microsoft::WRL::ComPtr<IMFStreamDescriptor> descriptor_;
    Microsoft::WRL::ComPtr<IMFVideoSampleAllocator> allocator_;
    Microsoft::WRL::ComPtr<IUnknown> d3dManager_;

    // Used by the thread while it runs.
    std::unique_ptr<FrameReader> reader_;
    std::vector<BYTE> picture_;
    std::vector<BYTE> nv12_;
    UINT64 pictureVersion_ = 0;
    bool isNv12_ = true;

    // The samples that were asked for and are not delivered yet, one token each.
    std::mutex requestsMutex_;
    std::deque<Microsoft::WRL::ComPtr<IUnknown>> requests_;
    bool accepting_ = false;
    HANDLE requested_ = nullptr;
    HANDLE stop_ = nullptr;
    std::thread thread_;
};

class MediaSource final : public Microsoft::WRL::RuntimeClass<Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>,
    Microsoft::WRL::ChainInterfaces<IMFMediaSourceEx, IMFMediaSource, IMFMediaEventGenerator>, IMFGetService, IKsControl, IMFSampleAllocatorControl>
{
public:
    ~MediaSource() override;
    HRESULT RuntimeClassInitialize(IMFAttributes* activatorAttributes);

    // IMFMediaEventGenerator
    IFACEMETHODIMP BeginGetEvent(IMFAsyncCallback* callback, IUnknown* state) override;
    IFACEMETHODIMP EndGetEvent(IMFAsyncResult* result, IMFMediaEvent** event) override;
    IFACEMETHODIMP GetEvent(DWORD flags, IMFMediaEvent** event) override;
    IFACEMETHODIMP QueueEvent(MediaEventType type, REFGUID extendedType, HRESULT status, const PROPVARIANT* value) override;

    // IMFMediaSource
    IFACEMETHODIMP GetCharacteristics(DWORD* characteristics) override;
    IFACEMETHODIMP CreatePresentationDescriptor(IMFPresentationDescriptor** descriptor) override;
    IFACEMETHODIMP Start(IMFPresentationDescriptor* descriptor, const GUID* timeFormat, const PROPVARIANT* position) override;
    IFACEMETHODIMP Stop() override;
    IFACEMETHODIMP Pause() override;
    IFACEMETHODIMP Shutdown() override;

    // IMFMediaSourceEx
    IFACEMETHODIMP GetSourceAttributes(IMFAttributes** attributes) override;
    IFACEMETHODIMP GetStreamAttributes(DWORD streamId, IMFAttributes** attributes) override;
    IFACEMETHODIMP SetD3DManager(IUnknown* manager) override;

    // IMFGetService
    IFACEMETHODIMP GetService(REFGUID service, REFIID riid, LPVOID* object) override;

    // IMFSampleAllocatorControl
    IFACEMETHODIMP SetDefaultAllocator(DWORD streamId, IUnknown* allocator) override;
    IFACEMETHODIMP GetAllocatorUsage(DWORD streamId, DWORD* inputStreamId, MFSampleAllocatorUsage* usage) override;

    // IKsControl
    IFACEMETHODIMP KsProperty(PKSPROPERTY property, ULONG propertyLength, LPVOID data, ULONG dataLength, ULONG* returned) override;
    IFACEMETHODIMP KsMethod(PKSMETHOD method, ULONG methodLength, LPVOID data, ULONG dataLength, ULONG* returned) override;
    IFACEMETHODIMP KsEvent(PKSEVENT event, ULONG eventLength, LPVOID data, ULONG dataLength, ULONG* returned) override;

private:
    std::mutex mutex_;
    bool shutdown_ = false;
    bool streamWasSelected_ = false;
    Microsoft::WRL::ComPtr<IMFMediaEventQueue> events_;
    Microsoft::WRL::ComPtr<IMFAttributes> attributes_;
    Microsoft::WRL::ComPtr<IMFPresentationDescriptor> descriptor_;
    Microsoft::WRL::ComPtr<MediaStream> stream_;
};
