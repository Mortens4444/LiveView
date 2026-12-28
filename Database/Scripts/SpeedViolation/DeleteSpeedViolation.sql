-- The pictures of a car that is not wanted (Status = 0) were kept only for this.
DECLARE @Plates TABLE (Id INT, ImageId INT);

INSERT INTO @Plates
SELECT ReadLicensePlates.Id, ImageId FROM ReadLicensePlates
JOIN SpeedViolations ON ReadLicensePlates.Id IN (FirstReadLicensePlateId, SecondReadLicensePlateId)
WHERE SpeedViolations.Id = @Id AND Status = 0
	AND NOT EXISTS (SELECT 1 FROM SpeedViolations AS Other WHERE Other.Id <> @Id AND ReadLicensePlates.Id IN (Other.FirstReadLicensePlateId, Other.SecondReadLicensePlateId));

DELETE FROM SpeedViolations WHERE Id = @Id;

DELETE FROM ReadLicensePlates WHERE Id IN (SELECT Id FROM @Plates);

DELETE FROM SavedImages WHERE Id IN (SELECT ImageId FROM @Plates);