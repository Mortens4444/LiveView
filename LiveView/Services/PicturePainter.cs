using LiveView.Dto;
using Mtf.Network.Services;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace LiveView.Services
{
    /// <summary>Reads a picture and paints it as a <see cref="PictureView"/> tells.</summary>
    public static class PicturePainter
    {
        /// <summary>Larger pictures are made smaller: LiveView is a 32 bit program, a photo of a phone would need 200 MB.</summary>
        private const int MaximumSize = 4096;

        private const int OrientationProperty = 0x0112;

        /// <summary>The picture, turned as the camera was held; null when it cannot be read.</summary>
        public static Bitmap Decode(byte[] encoded)
        {
            try
            {
                // The decoder gives only the pixels, without the orientation. A picture that is read here needs its stream until it is copied.
                using (var stream = new MemoryStream(encoded, false))
                using (var image = FrameDecoder.IsWebP(encoded) ? FrameDecoder.Decode(encoded) : Image.FromStream(stream))
                {
                    if (image.PropertyIdList.Contains(OrientationProperty))
                    {
                        image.RotateFlip(GetRotation(image.GetPropertyItem(OrientationProperty).Value[0]));
                    }

                    return Copy(image);
                }
            }
            catch (Exception)
            {
                // GDI+ reports an unknown picture format with an OutOfMemoryException.
                return null;
            }
        }

        /// <summary>A copy that can be painted fast.</summary>
        public static Bitmap Copy(Image image)
        {
            var scale = Math.Min(1.0, (double)MaximumSize / Math.Max(image.Width, image.Height));
            var result = new Bitmap(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)), PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(result))
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                graphics.DrawImage(image, 0, 0, result.Width, result.Height);
            }

            return result;
        }

        /// <param name="opacity">From 0 (not seen) to 1.</param>
        /// <param name="fast">While the picture is being moved.</param>
        public static void Paint(Graphics graphics, Image picture, Rectangle place, PictureView view, float opacity = 1, bool fast = false)
        {
            if (picture == null || place.Width <= 0 || place.Height <= 0 || opacity <= 0)
            {
                return;
            }

            var state = graphics.Save();
            try
            {
                graphics.SetClip(place, CombineMode.Intersect);
                graphics.InterpolationMode = fast ? InterpolationMode.Low : InterpolationMode.HighQualityBilinear;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                var scale = Math.Min((float)place.Width / picture.Width, (float)place.Height / picture.Height) * view.Scale;
                graphics.TranslateTransform(place.X + place.Width / 2f + view.X * place.Height, place.Y + place.Height / 2f + view.Y * place.Height);
                graphics.RotateTransform(view.Angle);
                graphics.ScaleTransform(scale, scale);
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetColorMatrix(CreateColorMatrix(view, opacity));
                    graphics.DrawImage(picture, new[] { new PointF(-picture.Width / 2f, -picture.Height / 2f), new PointF(picture.Width / 2f, -picture.Height / 2f), new PointF(-picture.Width / 2f, picture.Height / 2f) },
                        new RectangleF(0, 0, picture.Width, picture.Height), GraphicsUnit.Pixel, attributes);
                }
            }
            finally
            {
                graphics.Restore(state);
            }
        }

        private static ColorMatrix CreateColorMatrix(PictureView view, float opacity)
        {
            // The middle gray keeps its color when the contrast changes.
            var contrast = MathF.Pow(4, view.Contrast);
            var offset = (1 - contrast) / 2 + view.Brightness;
            return new ColorMatrix
            {
                Matrix00 = contrast,
                Matrix11 = contrast,
                Matrix22 = contrast,
                Matrix33 = opacity,
                Matrix40 = offset,
                Matrix41 = offset,
                Matrix42 = offset
            };
        }

        private static RotateFlipType GetRotation(byte orientation)
        {
            return orientation switch
            {
                2 => RotateFlipType.RotateNoneFlipX,
                3 => RotateFlipType.Rotate180FlipNone,
                4 => RotateFlipType.Rotate180FlipX,
                5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone,
                7 => RotateFlipType.Rotate270FlipX,
                8 => RotateFlipType.Rotate270FlipNone,
                _ => RotateFlipType.RotateNoneFlipNone
            };
        }
    }
}
