using LiveView.Core.Services;
using Mtf.LanguageService;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace LiveView.Services
{
    /// <summary>The "no signal" picture with the text that the user must not view the camera.</summary>
    public static class NoPermissionPicture
    {
        public const string Text = "No permission";

        private const int Width = 480;
        private const int Height = 280;
        private const int Margin = 12;
        private const float LargestFontSize = 100;

        /// <summary>PNG, with the text in the language of the program.</summary>
        public static byte[] Create()
        {
            // Every word in its own line: the objects of a map are small, the letters have to be large.
            var text = Lng.Elem(Text).Replace(" ", Environment.NewLine, StringComparison.Ordinal);
            using (var picture = new Bitmap(Width, Height))
            using (var noSignal = Properties.Resources.nosignal)
            using (var graphics = Graphics.FromImage(picture))
            using (var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var background = new SolidBrush(Color.FromArgb(200, Color.Black)))
            using (var stream = new MemoryStream())
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
                graphics.DrawImage(noSignal, 0, 0, Width, Height);

                SizeF size;
                using (var largest = CreateFont(LargestFontSize))
                {
                    size = graphics.MeasureString(text, largest, PointF.Empty, format);
                }

                var scale = Math.Min(1, Math.Min((Width - 4 * Margin) / size.Width, (Height - 4 * Margin) / size.Height));
                using (var font = CreateFont(LargestFontSize * scale))
                {
                    var height = size.Height * scale + 2 * Margin;
                    graphics.FillRectangle(background, 0, (Height - height) / 2, Width, height);
                    graphics.DrawString(text, font, Brushes.White, new PointF(Width / 2F, Height / 2F), format);
                }

                picture.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }
        }

        private static Font CreateFont(float size)
        {
            return new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel);
        }
    }
}
