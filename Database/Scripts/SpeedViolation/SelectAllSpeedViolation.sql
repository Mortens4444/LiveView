SELECT SpeedViolations.Id, FirstReadLicensePlateId, SecondReadLicensePlateId, DistanceInMeters, SpeedLimit, FirstPlate.LicensePlate,
	FirstPlate.CameraId AS FirstCameraId, FirstPlate.ReadDate AS FirstReadDate, SecondPlate.CameraId AS SecondCameraId, SecondPlate.ReadDate AS SecondReadDate
FROM SpeedViolations
JOIN ReadLicensePlates AS FirstPlate ON FirstPlate.Id = FirstReadLicensePlateId
JOIN ReadLicensePlates AS SecondPlate ON SecondPlate.Id = SecondReadLicensePlateId
ORDER BY SecondPlate.ReadDate DESC;