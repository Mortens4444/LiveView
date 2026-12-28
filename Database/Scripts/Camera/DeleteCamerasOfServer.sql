DELETE FROM CameraFunctions WHERE CameraId IN (SELECT Id FROM Cameras WHERE VideoServerId = @VideoServerId);

DELETE FROM RoadSections WHERE FirstCameraId IN (SELECT Id FROM Cameras WHERE VideoServerId = @VideoServerId)
    OR SecondCameraId IN (SELECT Id FROM Cameras WHERE VideoServerId = @VideoServerId);

UPDATE Cameras SET PartnerCameraId = NULL WHERE PartnerCameraId IN (SELECT Id FROM Cameras WHERE VideoServerId = @VideoServerId);

DELETE FROM Cameras WHERE VideoServerId = @VideoServerId;