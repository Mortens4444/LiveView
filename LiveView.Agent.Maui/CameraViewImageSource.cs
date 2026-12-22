using Camera.MAUI;
using LiveView.Agent.Maui.Services;
using Mtf.Network.Interfaces;

namespace LiveView.Agent.Maui
{
    /// <summary>
    /// Takes the frames of the camera preview. Where the platform can encode WebP (<see cref="WebPEncoder.IsSupported"/>)
    /// the frames leave as WebP, otherwise as PNG; the capture server sends them as they are either way.
    /// </summary>
    public class CameraViewImageSource : ICompressibleImageSource
    {
        private readonly CameraView cameraView;
        private bool compress = WebPEncoder.IsSupported;

        public CameraViewImageSource(CameraView cameraView)
        {
            this.cameraView = cameraView;
        }

        /// <summary>
        /// Can only be switched on where the platform encodes WebP.
        /// </summary>
        public bool Compress
        {
            get => compress;
            set => compress = value && WebPEncoder.IsSupported;
        }

        /// <summary>
        /// Returns null when there is no frame (the camera does not play), so the capture server reports a failure
        /// instead of sending an empty frame.
        /// </summary>
        public async Task<byte[]?> CaptureAsync(CancellationToken token)
        {
            if (!compress)
            {
                return await CaptureSnapshotAsync(Camera.MAUI.ImageFormat.PNG, token).ConfigureAwait(false);
            }

            // JPEG is much cheaper to produce than PNG, and it is only decoded again for the WebP encoder.
            var jpeg = await CaptureSnapshotAsync(Camera.MAUI.ImageFormat.JPEG, token).ConfigureAwait(false);
            return jpeg == null ? null : WebPEncoder.Encode(jpeg);
        }

        private async Task<byte[]?> CaptureSnapshotAsync(Camera.MAUI.ImageFormat imageFormat, CancellationToken token)
        {
            if (cameraView.GetSnapShot(imageFormat) is not StreamImageSource streamImageSource)
            {
                return null;
            }

            using var stream = await streamImageSource.Stream(token).ConfigureAwait(false);
            if (stream == null)
            {
                return null;
            }

            using var memoryStream = new MemoryStream();
            await stream.CopyToAsync(memoryStream, token).ConfigureAwait(false);
            return memoryStream.Length == 0 ? null : memoryStream.ToArray();
        }
    }
}
