-- The cameras are deleted with the server, but not what refers to them.
DELETE FROM CameraFunctions WHERE CameraId IN (SELECT Id FROM Cameras WHERE VideoServerId = @Id);

UPDATE Cameras SET PartnerCameraId = NULL WHERE PartnerCameraId IN (SELECT Id FROM Cameras WHERE VideoServerId = @Id);

DELETE FROM VideoServers WHERE Id = @Id;