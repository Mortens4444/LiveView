using Mtf.MessageBoxes;
using Mtf.Network;
using System;

namespace LiveView.Core.Services.Net
{
    public class MyVideoCaptureClient : VideoCaptureClient
    {
        private byte[] previousFrame = Array.Empty<byte>();

        public event EventHandler FrameUnchanged;

        public MyVideoCaptureClient(string serverIp, int serverPort) : base(serverIp, serverPort)
        {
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

                previousFrame = (byte[])fullImageData.Clone();

                base.OnFrameArrived(fullImageData);
            }
            catch (Exception ex)
            {
                DebugErrorBox.Show(ex);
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
