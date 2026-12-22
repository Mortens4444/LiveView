using Mtf.Network;
using System;

namespace LiveView.Core.Services.Net
{
    public class MyVideoCaptureClient : VideoCaptureClient
    {
        private byte[] previousFrame = Array.Empty<byte>();

        public event EventHandler FrameUnchanged;

        /// <param name="password">
        /// The camera stream password (<see cref="CameraStreamPassword.Get"/>): the agents send the picture only to a client
        /// that knows it. Read it where a failure can be handled: reading may fail.
        /// </param>
        public MyVideoCaptureClient(string serverIp, int serverPort, string password) : base(serverIp, serverPort)
        {
            Password = password;
        }

        protected override void OnFrameArrived(byte[] fullImageData)
        {
            try
            {
                if (IsSameAsPrevious(fullImageData))
                {
                    FrameUnchanged?.Invoke(this, EventArgs.Empty);
                    return;
                }

                // Every frame is a new array of its own (Mtf.Network 3.0.0), so keeping the reference is enough.
                previousFrame = fullImageData;

                base.OnFrameArrived(fullImageData);
            }
            catch (Exception ex)
            {
                // Only a FrameUnchanged handler can throw here: base.OnFrameArrived reports its own failures the same way.
                OnErrorOccurred(ex);
            }
        }

        /// <summary>
        /// Compares with SIMD instructions instead of byte by byte: it runs on the receiving thread for every frame.
        /// </summary>
        private bool IsSameAsPrevious(byte[] currentFrame)
        {
            return currentFrame.AsSpan().SequenceEqual(previousFrame);
        }
    }
}
