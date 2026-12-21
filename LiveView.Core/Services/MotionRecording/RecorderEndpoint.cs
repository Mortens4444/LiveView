using System;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>Where and how the camera windows reach the recorder service, see <see cref="RecorderRegistration"/> and <see cref="RecorderLocator"/>.</summary>
    public sealed class RecorderEndpoint
    {
        public string MachineName { get; set; }

        /// <summary>Host name or IP address.</summary>
        public string Address { get; set; }

        public int Port { get; set; }

        /// <summary>SHA-256 hash of the TLS certificate of the recorder, the only certificate the clients accept.</summary>
        public string CertificateHash { get; set; }

        /// <summary>The password of <see cref="CameraStreamServer.UserName"/>.</summary>
        public string AccessKey { get; set; }

        public DateTime LastSeenUtc { get; set; }

        public string BaseUrl => $"https://{Address}:{Port}/";

        public override string ToString()
        {
            return $"{MachineName} ({Address}:{Port})";
        }
    }
}
