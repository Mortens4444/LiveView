#if ANDROID
using Android.Graphics;
#endif

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// Encodes a picture with the platform's own encoder, as JPEG or as WebP. Mtf.Network cannot do it on a phone: its
    /// decoder needs System.Drawing, which only works on Windows. Only Android has a WebP encoder.
    /// </summary>
    public static class PictureEncoder
    {
#if ANDROID
        /// <summary>
        /// The same quality as in Mtf.Network's ImageUtils.
        /// </summary>
        public const int Quality = 80;

        public static bool IsWebPSupported => true;

        /// <summary>
        /// Returns null when the picture cannot be encoded.
        /// </summary>
        /// <param name="compress">WebP instead of JPEG: half as much data, but it takes seven times as long (150 ms for 1280 x 720 pixels).</param>
        public static byte[]? Encode(Bitmap bitmap, bool compress)
        {
            using var stream = new MemoryStream();
            return bitmap.Compress(compress ? GetWebPFormat() : Bitmap.CompressFormat.Jpeg!, Quality, stream) ? stream.ToArray() : null;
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
        public static bool IsWebPSupported => false;
#endif
    }
}
