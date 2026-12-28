using Mtf.Network.Services;
using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Controls
{
    /// <summary>A stored picture with a text above it.</summary>
    public sealed class LicensePlatePicture : UserControl
    {
        private readonly PictureBox picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = SystemColors.AppWorkspace };
        private readonly Label title = new Label { Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft, Height = 20, UseMnemonic = false };

        public LicensePlatePicture()
        {
            Dock = DockStyle.Fill;
            Controls.Add(picture);
            Controls.Add(title);
            title.Visible = false;
        }

        /// <param name="encoded">JPEG, PNG or WebP. Null: no picture.</param>
        public void ShowPicture(byte[] encoded, string text = "")
        {
            var previous = picture.Image;
            picture.Image = encoded == null ? null : FrameDecoder.Decode(encoded);
            previous?.Dispose();
            title.Text = text;
            title.Visible = text.Length > 0;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                picture.Image?.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
