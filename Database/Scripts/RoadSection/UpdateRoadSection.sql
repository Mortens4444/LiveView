UPDATE RoadSections SET
	FirstCameraId = @FirstCameraId,
	SecondCameraId = @SecondCameraId,
	DistanceInMeters = @DistanceInMeters,
	SpeedLimit = @SpeedLimit
WHERE Id = @Id;