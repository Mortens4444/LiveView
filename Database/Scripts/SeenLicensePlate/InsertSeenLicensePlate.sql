INSERT INTO SeenLicensePlates
	(SeenDate, LicensePlate, CameraId, Confidence, Status)
VALUES
	(@SeenDate, @LicensePlate, @CameraId, @Confidence, @Status);