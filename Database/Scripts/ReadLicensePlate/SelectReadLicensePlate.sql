SELECT ReadLicensePlates.Id, ReadDate, LicensePlate, ReadLicensePlates.CameraId, ImageId, Confidence, Status, SavedImages.Image
FROM ReadLicensePlates
JOIN SavedImages ON SavedImages.Id = ReadLicensePlates.ImageId
WHERE ReadLicensePlates.Id = @Id;