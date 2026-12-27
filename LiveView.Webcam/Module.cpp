#include "Activator.h"
#include <mfvirtualcamera.h>

using Microsoft::WRL::ComPtr;
using Microsoft::WRL::InProc;
using Microsoft::WRL::MakeAndInitialize;
using Microsoft::WRL::Module;

CoCreatableClass(Activator);

namespace
{
    HINSTANCE instance;

    std::wstring GetClassIdText()
    {
        wchar_t text[64] = {};
        return StringFromGUID2(__uuidof(Activator), text, ARRAYSIZE(text)) ? text : L"";
    }

    std::wstring GetClassKey()
    {
        return L"Software\\Classes\\CLSID\\" + GetClassIdText();
    }

    LSTATUS SetValue(const std::wstring& key, LPCWSTR name, const std::wstring& value)
    {
        return RegSetKeyValueW(HKEY_LOCAL_MACHINE, key.c_str(), name, REG_SZ, value.c_str(), static_cast<DWORD>((value.size() + 1) * sizeof(wchar_t)));
    }
}

HRESULT Activator::RuntimeClassInitialize()
{
    const HRESULT hr = MFCreateAttributes(&attributes_, 4);
    return FAILED(hr) ? hr : attributes_->SetGUID(MFT_TRANSFORM_CLSID_Attribute, __uuidof(Activator));
}

IFACEMETHODIMP Activator::ActivateObject(REFIID riid, void** object)
{
    if (!object)
    {
        return E_POINTER;
    }
    *object = nullptr;

    // The same source until it is shut down.
    std::lock_guard<std::mutex> lock(mutex_);
    DWORD characteristics;
    if (!source_ || FAILED(source_->GetCharacteristics(&characteristics)))
    {
        source_.Reset();
        const HRESULT hr = MakeAndInitialize<MediaSource>(&source_, attributes_.Get());
        if (FAILED(hr))
        {
            return hr;
        }
    }
    return source_.CopyTo(riid, object);
}

IFACEMETHODIMP Activator::ShutdownObject()
{
    std::lock_guard<std::mutex> lock(mutex_);
    if (source_)
    {
        source_->Shutdown();
        source_.Reset();
    }
    return S_OK;
}

IFACEMETHODIMP Activator::DetachObject()
{
    std::lock_guard<std::mutex> lock(mutex_);
    source_.Reset();
    return S_OK;
}

BOOL APIENTRY DllMain(HINSTANCE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        instance = module;
        DisableThreadLibraryCalls(module);
    }
    return TRUE;
}

_Use_decl_annotations_
STDAPI DllGetClassObject(REFCLSID classId, REFIID riid, LPVOID* object)
{
    return Module<InProc>::GetModule().GetClassObject(classId, riid, object);
}

STDAPI DllCanUnloadNow()
{
    return Module<InProc>::GetModule().Terminate() ? S_OK : S_FALSE;
}

// For the developers: an elevated "regsvr32 LiveView.Webcam.dll", from a folder that Local Service can read and only administrators can write:
// the services of Windows load it from there.
STDAPI DllRegisterServer()
{
    wchar_t path[MAX_PATH] = {};
    const DWORD length = GetModuleFileNameW(instance, path, ARRAYSIZE(path));
    if (length == 0 || length == ARRAYSIZE(path))
    {
        return HRESULT_FROM_WIN32(ERROR_BAD_PATHNAME);
    }

    const std::wstring key = GetClassKey();
    LSTATUS status = SetValue(key, nullptr, L"LiveView Webcam");
    if (status == ERROR_SUCCESS)
    {
        status = SetValue(key + L"\\InprocServer32", nullptr, path);
    }
    if (status == ERROR_SUCCESS)
    {
        status = SetValue(key + L"\\InprocServer32", L"ThreadingModel", L"Both");
    }
    return HRESULT_FROM_WIN32(status);
}

STDAPI DllUnregisterServer()
{
    const LSTATUS status = RegDeleteTreeW(HKEY_LOCAL_MACHINE, GetClassKey().c_str());
    return status == ERROR_FILE_NOT_FOUND ? S_OK : HRESULT_FROM_WIN32(status);
}

// Adds a camera for the applications of this user, until LiveViewWebcamStop is called or this process ends. Called by LiveView.Agent.
STDAPI LiveViewWebcamStart(LPCWSTR name, LPCWSTR pipeName, IMFVirtualCamera** camera)
{
    if (!name || !pipeName || !camera)
    {
        return E_POINTER;
    }
    *camera = nullptr;

    // Not linked: Windows 10 does not have it.
    const HMODULE sensorGroup = LoadLibraryExW(L"mfsensorgroup.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    const auto createVirtualCamera = sensorGroup ? reinterpret_cast<decltype(&MFCreateVirtualCamera)>(GetProcAddress(sensorGroup, "MFCreateVirtualCamera")) : nullptr;
    if (!createVirtualCamera)
    {
        return HRESULT_FROM_WIN32(ERROR_OLD_WIN_VERSION);
    }

    HRESULT hr = MFStartup(MF_VERSION);
    if (FAILED(hr))
    {
        return hr;
    }

    ComPtr<IMFVirtualCamera> result;
    hr = createVirtualCamera(MFVirtualCameraType_SoftwareCameraSource, MFVirtualCameraLifetime_Session, MFVirtualCameraAccess_CurrentUser,
        name, GetClassIdText().c_str(), nullptr, 0, &result);
    if (SUCCEEDED(hr))
    {
        hr = result->SetString(WebcamPipeName, pipeName);
        if (SUCCEEDED(hr))
        {
            hr = result->Start(nullptr);
        }
        if (FAILED(hr))
        {
            result->Remove();
            result->Shutdown();
            result.Reset();
        }
    }
    if (FAILED(hr))
    {
        MFShutdown();
        return hr;
    }
    *camera = result.Detach();
    return S_OK;
}

STDAPI LiveViewWebcamStop(IMFVirtualCamera* camera)
{
    if (!camera)
    {
        return E_POINTER;
    }
    const HRESULT hr = camera->Remove();
    camera->Shutdown();
    camera->Release();
    MFShutdown();
    return hr;
}
