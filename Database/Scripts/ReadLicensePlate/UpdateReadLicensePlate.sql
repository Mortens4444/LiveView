UPDATE ReadLicensePlates SET
	LicensePlate = @LicensePlate,
	ReadDate = @ReadDate,
	CameraId = @CameraId,
	ImageId = @ImageId,
	Confidence = @Confidence,
	Status = @Status
WHERE Id = @Id;