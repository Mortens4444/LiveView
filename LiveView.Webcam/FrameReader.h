#pragma once
#include <windows.h>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

// The pictures of the camera, sent by LiveView.Agent through a named pipe (LiveView.Core\Services\Net\ScreenWebcams.cs):
// the length of a JPEG image (4 bytes, little endian), then the image. Length 0: there is no picture now.
// The agent captures the screen only while the pipe is open, so it is open only while an application uses the camera.
class FrameReader
{
public:
    static constexpr UINT32 Width = 1920;
    static constexpr UINT32 Height = 1080;

    // Only these pipes are opened: the name comes from another process.
    static constexpr wchar_t PipePrefix[] = L"\\\\.\\pipe\\LiveView.Webcam.";

    explicit FrameReader(std::wstring pipeName);
    ~FrameReader();
    FrameReader(const FrameReader&) = delete;
    FrameReader& operator=(const FrameReader&) = delete;

    // Copies the newest picture (32 bit BGR, Width x Height, black without a picture) when it is not the one with this version.
    bool GetPicture(std::vector<BYTE>& picture, UINT64& version);

private:
    void Run();
    void ReadPictures(HANDLE pipe);
    bool Read(HANDLE pipe, void* buffer, DWORD size);
    HRESULT Decode(std::vector<BYTE>& jpeg, std::vector<BYTE>& picture) const;
    void Publish(std::vector<BYTE>&& picture);

    const std::wstring pipeName_;
    HANDLE stop_;
    HANDLE readCompleted_;
    std::mutex mutex_;
    std::vector<BYTE> picture_;
    UINT64 version_ = 1;
    std::thread thread_;
};
