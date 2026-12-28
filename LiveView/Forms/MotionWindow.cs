using LiveView.Core.Extensions;
using LiveView.Core.Services.MotionRecording;
using Mtf.Controls.Video;
using Mtf.LanguageService;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Forms
{
    /// <summary>
    /// The live image of a recorded camera while there is motion on it, in the place and size of a full screen camera window (the newest of several is on top).
    /// It stays above the other windows, but does not take the focus from them. Opened and closed by the RecorderMotionMonitor.
    /// It is shown only when its first image has arrived: until then a "no signal" picture would cover what is under it.
    /// </summary>
    [System.ComponentModel.DesignerCategory("")]
    public sealed class MotionWindow : Form
    {
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int BufferSize = 409600;
        private const int ImageCheckIntervalInMs = 30;

        /// <summary>A window without an image is shown after this time: there is motion, but really no signal.</summary>
        private static readonly TimeSpan MaxImageWait = TimeSpan.FromSeconds(3);

        private readonly MortoGraphyWindow videoWindow;
        private readonly RecorderStreamSource source;
        private readonly Rectangle rectangle;
        private readonly ContextMenuStrip menu = new ContextMenuStrip();
        private readonly Timer imageTimer = new Timer { Interval = ImageCheckIntervalInMs };
        private Stopwatch opening;
        private bool live;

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

        /// <summary>Use it instead of Show: it connects to the camera, then the window appears with the first image.</summary>
        public void Open()
        {
            // The images are given to the control through its window handle.
            _ = Handle;
            _ = videoWindow.Handle;
            opening = Stopwatch.StartNew();
            imageTimer.Tick += ImageTimer_Tick;
            imageTimer.Start();
            videoWindow.Username = source.Username;
            videoWindow.Password = source.Password;
            videoWindow.ServerCertificateHash = source.CertificateHash;
            videoWindow.ErrorOccurred += VideoWindow_ErrorOccurred;
            videoWindow.Start(source.Url);
        }

        private void ImageTimer_Tick(object sender, EventArgs e)
        {
            if (videoWindow.Image != null || opening.Elapsed > MaxImageWait)
            {
                imageTimer.Stop();
                Show();
            }
        }

        /// <summary>The video window connects again by itself, but the replay would jump back to the images that were shown already. It is raised on a background thread.</summary>
        private void VideoWindow_ErrorOccurred(object sender, Mtf.Network.EventArg.ExceptionEventArgs e)
        {
            try
            {
                _ = BeginInvoke(new Action(() =>
                {
                    if (!live && !IsDisposed)
                    {
                        live = true;
                        videoWindow.Start(source.LiveUrl);
                    }
                }));
            }
            catch (InvalidOperationException)
            {
                // The window has been closed meanwhile.
            }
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

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            imageTimer.Stop();
            videoWindow.ErrorOccurred -= VideoWindow_ErrorOccurred;
            videoWindow.Stop();
            base.OnFormClosed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                imageTimer.Dispose();
                menu.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
