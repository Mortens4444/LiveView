DECLARE @ImageId INT = (SELECT ImageId FROM ReadLicensePlates WHERE Id = @Id);

DELETE FROM SpeedViolations WHERE FirstReadLicensePlateId = @Id OR SecondReadLicensePlateId = @Id;

DELETE FROM ReadLicensePlates WHERE Id = @Id;

DELETE FROM SavedImages WHERE Id = @ImageId;