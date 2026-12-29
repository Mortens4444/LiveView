using Mtf.Network;
using System;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// Receives the pictures of a video source (e.g. a webcam) of an agent as the agent sent them (JPEG, PNG or WebP): they are decoded only where they are shown.
    /// </summary>
    public sealed class EncodedPictureClient : VideoCaptureClient
    {
        /// <param name="password">The camera stream password (<see cref="CameraStreamPassword.Get"/>).</param>
        public EncodedPictureClient(string serverIp, int serverPort, string password) : base(serverIp, serverPort)
        {
            Password = password;
        }

        /// <summary>Raised on the receiving thread.</summary>
        public event Action<byte[]> PictureArrived;

        protected override void OnFrameArrived(byte[] fullImageData)
        {
            PictureArrived?.Invoke(fullImageData);
        }
    }
}
