#pragma once
#include "MediaSource.h"

// The class Windows creates for the camera (in the Camera Frame Server service, and in the programs that list the cameras).
// The CLSID is registered by the installer (LiveView.Installer\Webcam.wxs), or by "regsvr32 LiveView.Webcam.dll".
class __declspec(uuid("7E1C5B1B-6C0A-4B7E-8E57-2D8E5A7E9A34")) Activator final
    : public Microsoft::WRL::RuntimeClass<Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>, Microsoft::WRL::ChainInterfaces<IMFActivate, IMFAttributes>>
{
public:
    HRESULT RuntimeClassInitialize();

    // IMFActivate
    IFACEMETHODIMP ActivateObject(REFIID riid, void** object) override;
    IFACEMETHODIMP ShutdownObject() override;
    IFACEMETHODIMP DetachObject() override;

    // IMFAttributes: the ones of the camera, e.g. WebcamPipeName
    IFACEMETHODIMP GetItem(REFGUID key, PROPVARIANT* value) override { return attributes_->GetItem(key, value); }
    IFACEMETHODIMP GetItemType(REFGUID key, MF_ATTRIBUTE_TYPE* type) override { return attributes_->GetItemType(key, type); }
    IFACEMETHODIMP CompareItem(REFGUID key, REFPROPVARIANT value, BOOL* result) override { return attributes_->CompareItem(key, value, result); }
    IFACEMETHODIMP Compare(IMFAttributes* theirs, MF_ATTRIBUTES_MATCH_TYPE type, BOOL* result) override { return attributes_->Compare(theirs, type, result); }
    IFACEMETHODIMP GetUINT32(REFGUID key, UINT32* value) override { return attributes_->GetUINT32(key, value); }
    IFACEMETHODIMP GetUINT64(REFGUID key, UINT64* value) override { return attributes_->GetUINT64(key, value); }
    IFACEMETHODIMP GetDouble(REFGUID key, double* value) override { return attributes_->GetDouble(key, value); }
    IFACEMETHODIMP GetGUID(REFGUID key, GUID* value) override { return attributes_->GetGUID(key, value); }
    IFACEMETHODIMP GetStringLength(REFGUID key, UINT32* length) override { return attributes_->GetStringLength(key, length); }
    IFACEMETHODIMP GetString(REFGUID key, LPWSTR value, UINT32 size, UINT32* length) override { return attributes_->GetString(key, value, size, length); }
    IFACEMETHODIMP GetAllocatedString(REFGUID key, LPWSTR* value, UINT32* length) override { return attributes_->GetAllocatedString(key, value, length); }
    IFACEMETHODIMP GetBlobSize(REFGUID key, UINT32* size) override { return attributes_->GetBlobSize(key, size); }
    IFACEMETHODIMP GetBlob(REFGUID key, UINT8* value, UINT32 size, UINT32* length) override { return attributes_->GetBlob(key, value, size, length); }
    IFACEMETHODIMP GetAllocatedBlob(REFGUID key, UINT8** value, UINT32* size) override { return attributes_->GetAllocatedBlob(key, value, size); }
    IFACEMETHODIMP GetUnknown(REFGUID key, REFIID riid, LPVOID* value) override { return attributes_->GetUnknown(key, riid, value); }
    IFACEMETHODIMP SetItem(REFGUID key, REFPROPVARIANT value) override { return attributes_->SetItem(key, value); }
    IFACEMETHODIMP DeleteItem(REFGUID key) override { return attributes_->DeleteItem(key); }
    IFACEMETHODIMP DeleteAllItems() override { return attributes_->DeleteAllItems(); }
    IFACEMETHODIMP SetUINT32(REFGUID key, UINT32 value) override { return attributes_->SetUINT32(key, value); }
    IFACEMETHODIMP SetUINT64(REFGUID key, UINT64 value) override { return attributes_->SetUINT64(key, value); }
    IFACEMETHODIMP SetDouble(REFGUID key, double value) override { return attributes_->SetDouble(key, value); }
    IFACEMETHODIMP SetGUID(REFGUID key, REFGUID value) override { return attributes_->SetGUID(key, value); }
    IFACEMETHODIMP SetString(REFGUID key, LPCWSTR value) override { return attributes_->SetString(key, value); }
    IFACEMETHODIMP SetBlob(REFGUID key, const UINT8* value, UINT32 size) override { return attributes_->SetBlob(key, value, size); }
    IFACEMETHODIMP SetUnknown(REFGUID key, IUnknown* value) override { return attributes_->SetUnknown(key, value); }
    IFACEMETHODIMP LockStore() override { return attributes_->LockStore(); }
    IFACEMETHODIMP UnlockStore() override { return attributes_->UnlockStore(); }
    IFACEMETHODIMP GetCount(UINT32* count) override { return attributes_->GetCount(count); }
    IFACEMETHODIMP GetItemByIndex(UINT32 index, GUID* key, PROPVARIANT* value) override { return attributes_->GetItemByIndex(index, key, value); }
    IFACEMETHODIMP CopyAllItems(IMFAttributes* target) override { return attributes_->CopyAllItems(target); }

private:
    std::mutex mutex_;
    Microsoft::WRL::ComPtr<IMFAttributes> attributes_;
    Microsoft::WRL::ComPtr<MediaSource> source_;
};
