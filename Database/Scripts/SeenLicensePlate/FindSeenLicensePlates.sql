SELECT TOP (@MaxRows) Id, SeenDate, LicensePlate, CameraId, Confidence, Status
FROM SeenLicensePlates
WHERE CameraId IN @CameraIds AND (@LicensePlatePart = '' OR CHARINDEX(@LicensePlatePart, LicensePlate) > 0)
ORDER BY SeenDate DESC, Id DESC;