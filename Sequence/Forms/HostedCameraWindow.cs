using LiveView.Core.Services;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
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
        private const int SwHide = 0;
        private const int SwShowNoActivate = 4;
        private static readonly TimeSpan WindowTimeout = TimeSpan.FromSeconds(15);

        private readonly Process process;
        private IntPtr hostedWindow;

        public HostedCameraWindow(Process process)
        {
            this.process = process ?? throw new ArgumentNullException(nameof(process));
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
                var show = m.WParam != IntPtr.Zero;
                _ = Task.Run(() => SetHostedWindowVisible(show));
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

        /// <summary>
        /// The copy creates its window a little later: it is waited for. Its handle is kept: a hidden window is not the main window of its process any more.
        /// </summary>
        private void SetHostedWindowVisible(bool show)
        {
            try
            {
                var waited = Stopwatch.StartNew();
                while (hostedWindow == IntPtr.Zero && !process.HasExited && waited.Elapsed < WindowTimeout)
                {
                    process.Refresh();
                    hostedWindow = process.MainWindowHandle;
                    if (hostedWindow == IntPtr.Zero)
                    {
                        System.Threading.Thread.Sleep(100);
                    }
                }

                if (hostedWindow != IntPtr.Zero)
                {
                    NativeMethods.ShowWindow(hostedWindow, show ? SwShowNoActivate : SwHide);
                }
            }
            catch (InvalidOperationException)
            {
                // The copy has stopped.
            }
        }

        private static class NativeMethods
        {
            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        }
    }
}
