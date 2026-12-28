DELETE FROM CameraFunctions WHERE CameraId = @Id;

DELETE FROM RoadSections WHERE FirstCameraId = @Id OR SecondCameraId = @Id;

UPDATE Cameras SET PartnerCameraId = NULL WHERE PartnerCameraId = @Id;

DELETE FROM Cameras WHERE Id = @Id;