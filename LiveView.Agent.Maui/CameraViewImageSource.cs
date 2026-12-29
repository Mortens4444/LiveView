using Camera.MAUI;
using LiveView.Agent.Maui.Services;
using Mtf.Network.Interfaces;
#if ANDROID
using Android.Graphics;
using Android.Views;
#endif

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

#if ANDROID
        /// <summary>
        /// The longer side of the pictures in pixels, whatever the size of the screen is.
        /// </summary>
        private const int LongerSide = 1280;

        /// <summary>
        /// Returns null when there is no frame (the camera does not play), so the capture server reports a failure
        /// instead of sending an empty frame.
        /// </summary>
        public async Task<byte[]?> CaptureAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var (bitmap, rotation, isMirrored) = await MainThread.InvokeOnMainThreadAsync(TakePicture).ConfigureAwait(false);
            if (bitmap == null)
            {
                return null;
            }

            try
            {
                if (rotation != 0 || isMirrored)
                {
                    using var matrix = new Matrix();
                    matrix.PostRotate(rotation);
                    if (isMirrored)
                    {
                        matrix.PostScale(-1, 1);
                    }

                    var rotated = Bitmap.CreateBitmap(bitmap, 0, 0, bitmap.Width, bitmap.Height, matrix, false);
                    bitmap.Recycle();
                    bitmap.Dispose();
                    bitmap = rotated;
                }

                return compress ? WebPEncoder.Encode(bitmap) : EncodePng(bitmap);
            }
            finally
            {
                bitmap.Recycle();
                bitmap.Dispose();
            }
        }

        /// <summary>
        /// The picture straight from the view of the preview. GetSnapShot() of the library gives only the part that is
        /// on the screen, in the size of the screen, and it copies and encodes it several times.
        /// </summary>
        /// <returns>
        /// The picture, how many degrees it has to be turned (the phone is not held upright), and whether it is mirrored: Android shows the front cameras in
        /// a preview like a mirror, but the others have to see them (and the texts on their pictures) as they are.
        /// </returns>
        private (Bitmap? Bitmap, float Rotation, bool IsMirrored) TakePicture()
        {
            if (GetTextureView(cameraView) is not { IsAvailable: true, Width: > 0, Height: > 0 } textureView)
            {
                return (null, 0, false);
            }

            // The bitmap is taken before the transformation of the view, which restores the proportions of the camera and cuts
            // the edges off. The sides of the view after the transformation tell the proportions and the direction.
            using var transform = textureView.GetTransform(null)!;
            float[] sides = [textureView.Width, 0, 0, textureView.Height];
            transform.MapVectors(sides);
            var width = MathF.Sqrt((sides[0] * sides[0]) + (sides[1] * sides[1]));
            var height = MathF.Sqrt((sides[2] * sides[2]) + (sides[3] * sides[3]));
            var scale = LongerSide / MathF.Max(width, height);
            var bitmap = textureView.GetBitmap((int)MathF.Round(width * scale), (int)MathF.Round(height * scale));
            return (bitmap, MathF.Round(MathF.Atan2(sides[1], sides[0]) * 180 / MathF.PI), cameraView.Camera?.Position == CameraPosition.Front);
        }

        /// <summary>
        /// Another value for every picture that the preview shows.
        /// </summary>
        public static long GetPictureTime(CameraView cameraView)
        {
            return GetTextureView(cameraView)?.SurfaceTexture?.Timestamp ?? 0;
        }

        private static TextureView? GetTextureView(CameraView cameraView)
        {
            return (cameraView.Handler?.PlatformView as ViewGroup)?.GetChildAt(0) as TextureView;
        }

        private static byte[]? EncodePng(Bitmap bitmap)
        {
            using var stream = new MemoryStream();
            return bitmap.Compress(Bitmap.CompressFormat.Png!, 100, stream) ? stream.ToArray() : null;
        }
#else
        /// <summary>
        /// Returns null when there is no frame (the camera does not play), so the capture server reports a failure
        /// instead of sending an empty frame.
        /// </summary>
        public async Task<byte[]?> CaptureAsync(CancellationToken token)
        {
            if (cameraView.GetSnapShot(Camera.MAUI.ImageFormat.PNG) is not StreamImageSource streamImageSource)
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

        /// <summary>
        /// Another value for every picture that the preview shows. It is not known here, so it only changes with the time.
        /// </summary>
        public static long GetPictureTime(CameraView cameraView)
        {
            return Environment.TickCount64;
        }
#endif
    }
}
