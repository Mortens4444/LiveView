using System;
using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Services
{
    /// <summary>
    /// An invisible, top most window in the middle of the primary screen, as the owner of the questions and warnings shown at the start,
    /// before LiveView has a window of its own. Without an owner these boxes opened behind the other windows (e.g. the one LiveView was
    /// started from), so nobody saw them, and they closed themselves with their default answer.
    /// </summary>
    internal sealed class TopMostDialogOwner : IDisposable
    {
        public TopMostDialogOwner()
        {
            var screen = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 800, 600);
            Form = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(screen.Left + (screen.Width / 2), screen.Top + (screen.Height / 2)),
                Size = new Size(1, 1),
                Opacity = 0,
                TopMost = true
            };
            Form.Show();
            Form.Activate();
        }

        public Form Form { get; }

        public void Dispose()
        {
            Form.Close();
            Form.Dispose();
        }
    }
}
