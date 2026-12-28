INSERT INTO SpeedViolations
	(FirstReadLicensePlateId, SecondReadLicensePlateId, DistanceInMeters, SpeedLimit)
VALUES
	(@FirstReadLicensePlateId, @SecondReadLicensePlateId, @DistanceInMeters, @SpeedLimit);