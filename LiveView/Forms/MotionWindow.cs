using LiveView.Core.Services.MotionRecording;
using Mtf.Controls.Video;
using Mtf.LanguageService;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Forms
{
    /// <summary>
    /// The live image of a recorded camera while there is motion on it, in the bottom right corner of the primary screen (several popups: above and beside each other).
    /// It stays above the other windows, but does not take the focus from them. Opened and closed by the RecorderMotionMonitor.
    /// </summary>
    [System.ComponentModel.DesignerCategory("")]
    public sealed class MotionWindow : Form
    {
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int BufferSize = 409600;
        private static readonly Size DefaultPopupSize = new Size(480, 310);

        private readonly MortoGraphyWindow videoWindow;
        private readonly RecorderStreamSource source;

        /// <param name="slot">The number of the place on the screen: 0 is the bottom right corner, the next ones are above it, then to the left.</param>
        public MotionWindow(string cameraName, RecorderStreamSource source, int slot)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));

            SuspendLayout();
            videoWindow = new MortoGraphyWindow
            {
                Name = "videoWindow",
                Dock = DockStyle.Fill,
                BackColor = Color.Black,
                SizeMode = PictureBoxSizeMode.StretchImage,
                StreamType = Mtf.Controls.Enums.StreamType.Mjpeg,
                BufferSize = BufferSize,
                TabStop = false
            };
            Controls.Add(videoWindow);
            Name = nameof(MotionWindow);
            Text = $"{Lng.Elem("Motion")}: {cameraName}";
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = GetBounds(Screen.PrimaryScreen.WorkingArea, slot);
            ResumeLayout(false);
        }

        protected override bool ShowWithoutActivation => true;

        /// <summary>Not the TopMost property: that would activate the window when it is shown.</summary>
        protected override CreateParams CreateParams
        {
            get
            {
                var createParams = base.CreateParams;
                createParams.ExStyle |= WS_EX_TOPMOST;
                return createParams;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            videoWindow.Username = source.Username;
            videoWindow.Password = source.Password;
            videoWindow.ServerCertificateHash = source.CertificateHash;
            videoWindow.Start(source.Url);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            videoWindow.Stop();
            base.OnFormClosed(e);
        }

        private static Rectangle GetBounds(Rectangle screen, int slot)
        {
            var width = Math.Min(DefaultPopupSize.Width, screen.Width);
            var height = Math.Min(DefaultPopupSize.Height, screen.Height);
            var rows = screen.Height / height;
            var columns = screen.Width / width;
            var place = slot % (rows * columns);
            return new Rectangle(screen.Right - (((place / rows) + 1) * width), screen.Bottom - (((place % rows) + 1) * height), width, height);
        }
    }
}
