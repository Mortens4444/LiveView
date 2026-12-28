using System.Drawing;
using System.IO;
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

        /// <param name="jpeg">Null: no picture.</param>
        public void ShowPicture(byte[] jpeg, string text = "")
        {
            var previous = picture.Image;
            picture.Image = jpeg == null ? null : new Bitmap(new MemoryStream(jpeg, false));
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
