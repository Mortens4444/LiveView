using Mtf.Network.Services;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Services
{
    /// <summary>Paints the live picture of a camera onto a control (an object of the map), over its own image. Without a picture the image of the control is seen.</summary>
    public sealed class CameraPicturePainter : IDisposable
    {
        private const int DefaultRefreshIntervalInMs = 200;

        private readonly Control control;
        private readonly CameraPictureSource source;
        private readonly Timer timer = new Timer();
        private byte[] shown;
        private Image picture;
        private bool decoding;
        private bool disposed;

        /// <param name="source">It is disposed with the painter.</param>
        public CameraPicturePainter(Control control, CameraPictureSource source, int refreshIntervalInMs = DefaultRefreshIntervalInMs)
        {
            timer.Interval = refreshIntervalInMs;
            this.control = control;
            this.source = source;
            control.Paint += Control_Paint;
            control.Disposed += Control_Disposed;
            timer.Tick += Timer_Tick;
            timer.Start();
        }

        /// <summary>The text (not translated) that tells why there is no picture, null when there is one.</summary>
        public string Message => source.Message;

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            timer.Dispose();
            control.Paint -= Control_Paint;
            control.Disposed -= Control_Disposed;
            source.Dispose();
            SetPicture(null);
        }

        private void Control_Disposed(object sender, EventArgs e)
        {
            Dispose();
        }

        private async void Timer_Tick(object sender, EventArgs e)
        {
            var latest = source.Latest;
            if (decoding || ReferenceEquals(latest, shown))
            {
                return;
            }

            shown = latest;
            if (latest == null)
            {
                SetPicture(null);
                return;
            }

            decoding = true;
            try
            {
                // Decoding a large picture takes tens of milliseconds, and there may be many cameras on a map: not on the thread of the windows.
                var size = control.ClientSize;
                var decoded = await Task.Run(() => Decode(latest, size));
                if (disposed)
                {
                    decoded?.Dispose();
                }
                else if (decoded != null)
                {
                    SetPicture(decoded);
                }
            }
            finally
            {
                decoding = false;
            }
        }

        /// <summary>The picture in the size of the control with its own proportions, null when it cannot be read.</summary>
        private static Bitmap Decode(byte[] encoded, Size size)
        {
            if (size.Width <= 0 || size.Height <= 0)
            {
                return null;
            }

            try
            {
                using (var image = FrameDecoder.Decode(encoded))
                {
                    var scale = Math.Min((double)size.Width / image.Width, (double)size.Height / image.Height);
                    var width = Math.Max(1, (int)Math.Round(image.Width * scale));
                    var height = Math.Max(1, (int)Math.Round(image.Height * scale));
                    var result = new Bitmap(size.Width, size.Height);
                    using (var graphics = Graphics.FromImage(result))
                    {
                        graphics.Clear(Color.Black);
                        graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        graphics.PixelOffsetMode = PixelOffsetMode.Half;
                        graphics.DrawImage(image, (size.Width - width) / 2, (size.Height - height) / 2, width, height);
                    }

                    return result;
                }
            }
            catch (Exception)
            {
                // A damaged picture: the next one is shown. (GDI+ reports an unknown picture format with an OutOfMemoryException.)
                return null;
            }
        }

        private void SetPicture(Image newPicture)
        {
            var previous = picture;
            picture = newPicture;
            previous?.Dispose();
            if (!control.IsDisposed)
            {
                control.Invalidate();
            }
        }

        private void Control_Paint(object sender, PaintEventArgs e)
        {
            if (picture != null)
            {
                e.Graphics.DrawImage(picture, control.ClientRectangle);
            }
        }
    }
}
