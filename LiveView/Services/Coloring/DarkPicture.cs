using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LiveView.Services.Coloring
{
    /// <summary>The dark copy of a drawing on white paper, e.g. of a floor plan: the paper gets the color of the window, the black lines get white.</summary>
    public static class DarkPicture
    {
        /// <summary>A drawing on white paper is lighter than this on average (0-1); a photo or a satellite map is darker, and it would look bad inverted.</summary>
        private const float MinimumPaperBrightness = 0.65F;

        private const int SampleSize = 64;

        // How much the parts of a color add to its lightness.
        private static readonly float[] Lightness = { 0.213F, 0.715F, 0.072F };

        /// <returns>A new picture, or null when the picture is not a drawing on light paper: it is shown as it is.</returns>
        public static Bitmap Create(Image picture, Color background)
        {
            ArgumentNullException.ThrowIfNull(picture);
            if (GetBrightness(picture) < MinimumPaperBrightness)
            {
                return null;
            }

            using (var onPaper = DrawOnPaper(picture, picture.Width, picture.Height))
            using (var attributes = new ImageAttributes())
            {
                attributes.SetColorMatrix(GetInversion(background));
                var result = new Bitmap(onPaper.Width, onPaper.Height, PixelFormat.Format24bppRgb);
                using (var graphics = Graphics.FromImage(result))
                {
                    graphics.DrawImage(onPaper, new Rectangle(Point.Empty, result.Size), 0, 0, onPaper.Width, onPaper.Height, GraphicsUnit.Pixel, attributes);
                }

                return result;
            }
        }

        /// <summary>Only the lightness is inverted, the colors keep their hue: a red line stays red.</summary>
        private static ColorMatrix GetInversion(Color background)
        {
            var paper = new[] { background.R / 255F, background.G / 255F, background.B / 255F };
            var matrix = new ColorMatrix();
            for (var to = 0; to < paper.Length; to++)
            {
                for (var from = 0; from < paper.Length; from++)
                {
                    matrix[from, to] = (paper[to] - 1) * ((2 * Lightness[from]) - (from == to ? 1 : 0));
                }

                matrix[4, to] = 1;
            }

            return matrix;
        }

        private static float GetBrightness(Image picture)
        {
            using (var sample = DrawOnPaper(picture, SampleSize, SampleSize))
            {
                var sum = 0F;
                for (var y = 0; y < sample.Height; y++)
                {
                    for (var x = 0; x < sample.Width; x++)
                    {
                        sum += sample.GetPixel(x, y).GetBrightness();
                    }
                }

                return sum / (sample.Width * sample.Height);
            }
        }

        /// <summary>The transparent parts of a picture are white.</summary>
        private static Bitmap DrawOnPaper(Image picture, int width, int height)
        {
            var result = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            using (var graphics = Graphics.FromImage(result))
            {
                graphics.Clear(Color.White);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(picture, new Rectangle(0, 0, width, height));
            }

            return result;
        }
    }
}
