INSERT INTO Credentials (EncryptedUsername, EncryptedPassword, CredentialType)
VALUES (@EncryptedUsername, @EncryptedPassword, 2);

DECLARE @CredentialsId INT = SCOPE_IDENTITY();

INSERT INTO Cameras
    (VideoServerId, CameraName, Guid, Priority, RecorderIndex, CameraCredentialsId,
    IpAddress, StreamUrl, StreamId, VideoSourceId, PartnerCameraId, FullscreenMode,
    MotionTrigger, MotionTriggerMinimumLength, MotionRecording, MotionRecordingFolder, MotionPopup, Manufacturer, RecognizePlates,
    PermissionCamera)
SELECT
    @VideoServerId, @CameraName, @Guid, @Priority, @RecorderIndex, @CredentialsId,
    @IpAddress, @StreamUrl, @StreamId, @VideoSourceId, @PartnerCameraId, @FullscreenMode,
    @MotionTrigger, @MotionTriggerMinimumLength, @MotionRecording, @MotionRecordingFolder, @MotionPopup, @Manufacturer, @RecognizePlates,
    COALESCE((
        SELECT MIN(t1.PermissionCamera + 1)
        FROM Cameras t1
        LEFT JOIN Cameras t2 ON t1.PermissionCamera + 1 = t2.PermissionCamera
        WHERE t2.PermissionCamera IS NULL
    ), 1);