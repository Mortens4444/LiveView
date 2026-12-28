using Database.Enums;
using Database.Services.PasswordHashers;
using Mtf.Extensions.Interfaces;

namespace Database.Models;

public class Camera : IHaveGuid, IHaveId<int>, Mtf.Database.Interfaces.IHasIdentifier<int>
{
    private string encryptedUsername;

    public int Id { get; set; }

    public int? PartnerCameraId { get; set; }

    public int VideoServerId { get; set; }

    public string Guid { get; set; }

    public string CameraName { get; set; }

    /// <summary>A name of the camera URL finder (LiveView/Resources/CameraUrls) or any other text; null when it is not known.</summary>
    public string Manufacturer { get; set; }

    /// <summary>LiveView reads the license plates on its pictures, and looks for them among the wanted ones.</summary>
    public bool RecognizePlates { get; set; }

    public string IpAddress { get; set; }

    public CameraMode FullscreenMode { get; set; }

    public int? StreamId { get; set; }

    public string Username => CameraPasswordCryptor.UsernameDecrypt(encryptedUsername);

    public string EncryptedUsername
    {
        get => encryptedUsername;
        set => encryptedUsername = value;
    }

    public string EncryptedPassword { get; set; }

    public string ServerDisplayName { get; set; }

    public string ServerEncryptedUsername { get; set; }

    public string ServerEncryptedPassword { get; set; }

    public string StreamUrl { get; set; }

    public bool Actual { get; set; }

    public long? MotionTrigger { get; set; }

    public long? MotionTriggerMinimumLength { get; set; }

    public int Priority { get; set; }

    public int RecorderIndex { get; set; }

    public int? CameraId { get; set; }

    public long? VideoSourceId { get; set; }

    public int PermissionCamera { get; set; }

    /// <summary>The images of the camera are saved when there is motion, see LiveView.Core.Services.MotionRecording.</summary>
    public bool MotionRecording { get; set; }

    /// <summary>Where the images are saved (in a subfolder named after the camera); empty: the MotionRecording.Folder of the config.</summary>
    public string MotionRecordingFolder { get; set; }

    /// <summary>LiveView opens a popup window with the camera while the recorder service records a motion on it (see LiveView.Services.MotionRecording.RecorderMotionMonitor).</summary>
    public bool MotionPopup { get; set; } = true;

    public int CameraCredentialsId { get; set; }

    //public int VideoServerCredentialsId { get; set; }

    public override string ToString()
    {
        return $"{ServerDisplayName} - {CameraName}";
    }
}
