SELECT * FROM Cameras
WHERE Id IN @Ids
    AND (EXISTS (SELECT 1 FROM SavedImages WHERE CameraId = Cameras.Id)
        OR EXISTS (SELECT 1 FROM ReadLicensePlates WHERE CameraId = Cameras.Id))
ORDER BY CameraName;