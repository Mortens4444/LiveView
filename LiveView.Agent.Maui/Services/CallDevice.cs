using LiveView.Agent.Maui.Interfaces;

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// What a call needs from the phone. Only written for Android.
    /// </summary>
    public static class CallDevice
    {
#if ANDROID
        public static bool IsSupported => true;

        /// <param name="captured">Gets the sound of the microphone on its thread.</param>
        public static ICallSound OpenSound(Action<byte[]> captured)
        {
            return new CallSound(captured);
        }

        /// <summary>
        /// Rings, and tells it in a notification too when the app is not on the screen.
        /// </summary>
        public static void StartRinging(bool showNotification)
        {
            CallRinger.Start(showNotification);
        }

        public static void StopRinging()
        {
            CallRinger.Stop();
        }

        /// <summary>
        /// Shows an encoded picture. <see cref="Image.Source"/> would blink at every picture.
        /// </summary>
        /// <returns>The size of the picture, zero when it cannot be read.</returns>
        public static async Task<Size> ShowPictureAsync(Image image, byte[] picture)
        {
            var bitmap = await Android.Graphics.BitmapFactory.DecodeByteArrayAsync(picture, 0, picture.Length).ConfigureAwait(false);
            if (bitmap == null)
            {
                return Size.Zero;
            }

            await MainThread.InvokeOnMainThreadAsync(() => (image.Handler?.PlatformView as Android.Widget.ImageView)?.SetImageBitmap(bitmap)).ConfigureAwait(false);
            var size = new Size(bitmap.Width, bitmap.Height);

            // Only the reference of .NET, the view keeps the picture.
            bitmap.Dispose();
            return size;
        }
#else
        public static bool IsSupported => false;

        public static ICallSound OpenSound(Action<byte[]> captured)
        {
            throw new PlatformNotSupportedException();
        }

        public static void StartRinging(bool showNotification)
        {
        }

        public static void StopRinging()
        {
        }

        public static Task<Size> ShowPictureAsync(Image image, byte[] picture)
        {
            throw new PlatformNotSupportedException();
        }
#endif
    }
}
