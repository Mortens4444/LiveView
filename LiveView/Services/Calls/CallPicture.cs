using Mtf.Network.Services;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace LiveView.Services.Calls
{
    /// <summary>Makes the pictures of a camera small enough for a video call.</summary>
    public static class CallPicture
    {
        /// <summary>The longer side: the phone shows it on about half of its screen.</summary>
        private const int LongerSide = 640;

        private const long JpegQuality = 60;

        private static readonly ImageCodecInfo JpegEncoder = ImageCodecInfo.GetImageEncoders().First(encoder => encoder.FormatID == ImageFormat.Jpeg.Guid);

        /// <returns>JPEG; null when the picture cannot be read.</returns>
        public static byte[] Shrink(byte[] picture)
        {
            try
            {
                using (var image = FrameDecoder.Decode(picture))
                {
                    var scale = Math.Min(1.0, (double)LongerSide / Math.Max(image.Width, image.Height));
                    using (var small = new Bitmap(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)), PixelFormat.Format24bppRgb))
                    using (var stream = new MemoryStream())
                    using (var parameters = new EncoderParameters(1))
                    using (var quality = new EncoderParameter(Encoder.Quality, JpegQuality))
                    {
                        using (var graphics = Graphics.FromImage(small))
                        {
                            graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
                            graphics.PixelOffsetMode = PixelOffsetMode.Half;
                            graphics.DrawImage(image, 0, 0, small.Width, small.Height);
                        }

                        parameters.Param[0] = quality;
                        small.Save(stream, JpegEncoder, parameters);
                        return stream.ToArray();
                    }
                }
            }
            catch (Exception)
            {
                // A damaged picture: the next one is sent. (GDI+ reports an unknown picture format with an OutOfMemoryException.)
                return null;
            }
        }
    }
}
