using LiveView.Core.Services;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Sequence.Forms
{
    /// <summary>
    /// Stands for a camera window of a 32-bit copy of CameraApp (see <see cref="X86CameraHost"/>) among the camera windows of the grid:
    /// it is invisible itself, the grid shows and hides it like the other windows and it does the same with the window of the copy,
    /// and closing it stops the copy.
    /// </summary>
    public sealed class HostedCameraWindow : Form
    {
        private const int WmShowWindow = 0x0018;

        private readonly Process process;
        private readonly ProcessWindow hostedWindow;

        public HostedCameraWindow(Process process)
        {
            this.process = process ?? throw new ArgumentNullException(nameof(process));
            hostedWindow = new ProcessWindow(process);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);
            Opacity = 0;
            Text = $"Camera window of process {process.Id}";
        }

        protected override bool ShowWithoutActivation => true;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmShowWindow)
            {
                _ = hostedWindow.SetVisibleAsync(m.WParam != IntPtr.Zero);
            }

            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ProcessUtils.Kill(process);
                process.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
