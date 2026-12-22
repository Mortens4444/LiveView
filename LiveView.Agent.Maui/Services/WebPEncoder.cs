#if ANDROID
using Android.Graphics;
#endif

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// Re-encodes a JPEG or PNG frame as WebP with the platform's own encoder. Mtf.Network cannot do it on a phone: its
    /// decoder needs System.Drawing, which only works on Windows. Only Android has a WebP encoder.
    /// </summary>
    public static class WebPEncoder
    {
        /// <summary>
        /// The same quality as Mtf.Network's ImageUtils.DefaultWebPQuality.
        /// </summary>
        public const int Quality = 80;

#if ANDROID
        public static bool IsSupported => true;

        /// <summary>
        /// Returns null when the frame cannot be decoded or encoded.
        /// </summary>
        public static byte[]? Encode(byte[] encodedImage)
        {
            using var bitmap = BitmapFactory.DecodeByteArray(encodedImage, 0, encodedImage.Length);
            if (bitmap == null)
            {
                return null;
            }

            try
            {
                using var stream = new MemoryStream();
                return bitmap.Compress(GetWebPFormat(), Quality, stream) ? stream.ToArray() : null;
            }
            finally
            {
                bitmap.Recycle();
            }
        }

        private static Bitmap.CompressFormat GetWebPFormat()
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                return Bitmap.CompressFormat.WebpLossy!;
            }

            // Before API 30 Webp was the only WebP format; it is lossy below quality 100.
#pragma warning disable CA1422, CS0618
            return Bitmap.CompressFormat.Webp!;
#pragma warning restore CA1422, CS0618
        }
#else
        public static bool IsSupported => false;

        public static byte[]? Encode(byte[] encodedImage)
        {
            throw new PlatformNotSupportedException("WebP encoding is only available on Android.");
        }
#endif
    }
}
