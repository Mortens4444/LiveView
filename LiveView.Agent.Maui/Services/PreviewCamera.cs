using Camera.MAUI;
using LiveView.Agent.Maui.Interfaces;

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// The camera view of the main page: it only works while the app is on the screen.
    /// </summary>
    public sealed class PreviewCamera : IPhoneCameraDevice
    {
        private static readonly Size PictureSize = new(1280, 720);
        private static readonly TimeSpan PictureTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan LastPictureDelay = TimeSpan.FromMilliseconds(100);

        /// <summary>
        /// The first pictures of a camera are too dark or too bright.
        /// </summary>
        private static readonly TimeSpan ExposureDelay = TimeSpan.FromMilliseconds(500);

        private readonly CameraView cameraView;
        private readonly CameraViewImageSource pictures;

        public PreviewCamera(CameraView cameraView)
        {
            this.cameraView = cameraView;
            pictures = new CameraViewImageSource(cameraView);
        }

        public bool ClosesUnwatched => false;

        public bool IsLost => false;

        /// <summary>
        /// Opens the first camera, without waiting for its pictures.
        /// </summary>
        /// <returns>Null, or the reason why it cannot be opened.</returns>
        public async Task<string?> StartAsync(PhoneCamera camera)
        {
            cameraView.Camera = camera.Info;
            var result = await cameraView.StartCameraAsync(PictureSize);
            return result == CameraResult.Success ? null : result.ToString();
        }

        public async Task<string?> OpenAsync(PhoneCamera camera)
        {
            await cameraView.StopCameraAsync();

            // The view shows the last picture of the old camera until the first one of the new camera arrives.
            await Task.Delay(LastPictureDelay);
            var oldPicture = CameraViewImageSource.GetPictureTime(cameraView);
            if (await StartAsync(camera) is string error)
            {
                return error;
            }

            var startedAt = Environment.TickCount64;
            while (CameraViewImageSource.GetPictureTime(cameraView) == oldPicture)
            {
                if (Environment.TickCount64 - startedAt >= PictureTimeout.TotalMilliseconds)
                {
                    return "it sends no picture";
                }

                await Task.Delay(LastPictureDelay);
            }

            await Task.Delay(ExposureDelay);
            return null;
        }

        /// <exception cref="InvalidOperationException">The camera cannot be stopped.</exception>
        public async Task CloseAsync()
        {
            var result = await cameraView.StopCameraAsync();
            if (result != CameraResult.Success)
            {
                throw new InvalidOperationException($"The camera cannot be stopped: {result}");
            }
        }

        public Task<byte[]?> CaptureAsync(int longerSide, bool compress, CancellationToken token)
        {
            return pictures.CaptureAsync(longerSide, compress, token);
        }
    }
}
