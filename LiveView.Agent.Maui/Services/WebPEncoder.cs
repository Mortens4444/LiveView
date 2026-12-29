#if ANDROID
using Android.Graphics;
#endif

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// Encodes a picture as WebP with the platform's own encoder. Mtf.Network cannot do it on a phone: its
    /// decoder needs System.Drawing, which only works on Windows. Only Android has a WebP encoder.
    /// </summary>
    public static class WebPEncoder
    {
#if ANDROID
        /// <summary>
        /// The same quality as Mtf.Network's ImageUtils.DefaultWebPQuality.
        /// </summary>
        public const int Quality = 80;

        public static bool IsSupported => true;

        /// <summary>
        /// Returns null when the picture cannot be encoded.
        /// </summary>
        public static byte[]? Encode(Bitmap bitmap)
        {
            using var stream = new MemoryStream();
            return bitmap.Compress(GetWebPFormat(), Quality, stream) ? stream.ToArray() : null;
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
#endif
    }
}
