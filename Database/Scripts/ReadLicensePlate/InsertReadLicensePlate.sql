INSERT INTO SavedImages
	(CameraId, EventDate, StoreDate, Image)
VALUES
	(@CameraId, @ReadDate, GETUTCDATE(), @Image);

INSERT INTO ReadLicensePlates
	(LicensePlate, ReadDate, CameraId, ImageId, Confidence, Status)
VALUES
	(@LicensePlate, @ReadDate, @CameraId, SCOPE_IDENTITY(), @Confidence, @Status);