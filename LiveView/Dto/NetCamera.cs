using Database.Enums;
using System;

namespace LiveView.Dto
{
    public class NetCamera
    {
        public string IpAddress { get; set; } = String.Empty;

        public string Username { get; set; } = String.Empty;

        public string Password { get; set; } = String.Empty;

        public string Manufacturer { get; set; } = String.Empty;

        /// <summary>With the placeholders of <see cref="Database.Services.CameraUrl"/>, without the credentials.</summary>
        public string StreamUrl { get; set; } = String.Empty;

        /// <summary>The mode that shows the stream, null when the stream has not been tried.</summary>
        public CameraMode? Mode { get; set; }

        public int Channel { get; set; }

        public int Width { get; set; }

        public int Height { get; set; }

        public override string ToString()
        {
            return IpAddress;
        }
    }
}
