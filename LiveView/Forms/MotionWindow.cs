using LiveView.Core.Extensions;
using LiveView.Core.Services.MotionRecording;
using Mtf.Controls.Video;
using Mtf.LanguageService;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Forms
{
    /// <summary>
    /// The live image of a recorded camera while there is motion on it, in the place and size of a full screen camera window (the newest of several is on top).
    /// It stays above the other windows, but does not take the focus from them. Opened and closed by the RecorderMotionMonitor.
    /// </summary>
    [System.ComponentModel.DesignerCategory("")]
    public sealed class MotionWindow : Form
    {
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int BufferSize = 409600;

        private readonly MortoGraphyWindow videoWindow;
        private readonly RecorderStreamSource source;
        private readonly Rectangle rectangle;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();

        /// <param name="rectangle">The bounds of the display of the full screen cameras.</param>
        public MotionWindow(string cameraName, RecorderStreamSource source, Rectangle rectangle)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.rectangle = rectangle;
            Text = $"{Lng.Elem("Motion")}: {cameraName}";
            _ = menu.Items.Add(Lng.Elem("Close"), null, (sender, e) => Close());

            SuspendLayout();
            videoWindow = new MortoGraphyWindow
            {
                Name = "videoWindow",
                Dock = DockStyle.Fill,
                BackColor = Color.Black,
                SizeMode = PictureBoxSizeMode.StretchImage,
                StreamType = Mtf.Controls.Enums.StreamType.Mjpeg,
                BufferSize = BufferSize,
                ContextMenuStrip = menu,
                OverlayFont = new Font("Arial", 32F, FontStyle.Bold),
                OverlayLocation = new Point(10, 10),
                OverlayText = Text,
                TabStop = false
            };
            Controls.Add(videoWindow);
            Name = nameof(MotionWindow);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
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

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            this.SetFormRegion(rectangle);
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                menu.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
