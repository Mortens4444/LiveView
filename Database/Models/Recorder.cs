using Mtf.Extensions.Interfaces;
using System;

namespace Database.Models;

/// <summary>
/// A running LiveView.Recorder service: it records the motion of the cameras and serves their MJPEG streams to the camera windows
/// (https://Address:Port/camera/{id}, Basic authentication with the user "liveview" and the access key, certificate pinned by its hash).
/// The service writes its own row at start and refreshes <see cref="LastSeen"/> while it runs.
/// </summary>
public class Recorder : IHaveId<int>, Mtf.Database.Interfaces.IHasIdentifier<int>
{
    public int Id { get; set; }

    /// <summary>The computer the service runs on; one row per computer.</summary>
    public string MachineName { get; set; }

    /// <summary>The host name or IP address the camera windows connect to.</summary>
    public string Address { get; set; }

    public int Port { get; set; }

    /// <summary>SHA-256 hash of the TLS certificate of the service (uppercase hexadecimal).</summary>
    public string CertificateHash { get; set; }

    /// <summary>The access key, encrypted like the camera passwords (CameraPasswordCryptor).</summary>
    public string EncryptedAccessKey { get; set; }

    /// <summary>UTC time of the last sign of life of the service.</summary>
    public DateTime LastSeen { get; set; }

    public string Version { get; set; }

    public override string ToString()
    {
        return $"{MachineName} ({Address}:{Port})";
    }
}
