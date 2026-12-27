DELETE FROM CameraFunctions WHERE CameraId = @Id;

UPDATE Cameras SET PartnerCameraId = NULL WHERE PartnerCameraId = @Id;

DELETE FROM Cameras WHERE Id = @Id;