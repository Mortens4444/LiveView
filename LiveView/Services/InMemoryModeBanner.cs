using LiveView.Core.Services.Logging;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Services
{
    /// <summary>
    /// A red bar at the top of a window while LiveView runs without its database (in-memory mode). The warning at the start closes itself
    /// (an unattended start must not stop there), so this bar keeps telling why, and what is lost at exit, as long as the window is open.
    /// </summary>
    public static class InMemoryModeBanner
    {
        /// <summary>Why the database is not used, set by the start of the application.</summary>
        public static string Reason { get; set; }

        public static void Attach(Form form)
        {
            if (form == null)
            {
                throw new ArgumentNullException(nameof(form));
            }

            var label = new Label
            {
                Name = "lblInMemoryMode",
                Dock = DockStyle.Top,
                AutoSize = false,
                BackColor = Color.DarkRed,
                ForeColor = Color.White,
                Font = new Font(form.Font, FontStyle.Bold),
                Padding = new Padding(6, 4, 6, 4),
                TextAlign = ContentAlignment.MiddleLeft,
                Text = GetText()
            };

            // Added last, so it is docked before the panel that fills the window: it stays on top.
            form.Controls.Add(label);
            void Resize(object sender, EventArgs e) => label.Height = GetHeight(label);
            form.Resize += Resize;
            label.Height = GetHeight(label);
        }

        private static string GetText()
        {
            var text = "IN-MEMORY MODE: the database is not available";
            if (!String.IsNullOrWhiteSpace(Reason))
            {
                text += $" ({Reason.Trim()})";
            }

            text += ". Cameras and settings are saved to a file, but users, groups, grids, sequences and the log are lost when LiveView closes.";
            var logFile = LogServiceProviderFactoryHelper.FileLog?.CurrentFilePath;
            if (logFile != null)
            {
                text += $" Log: {logFile}";
            }

            return text;
        }

        private static int GetHeight(Label label)
        {
            var width = Math.Max(100, label.Parent?.ClientSize.Width ?? label.Width) - label.Padding.Horizontal;
            var size = TextRenderer.MeasureText(label.Text, label.Font, new Size(width, Int32.MaxValue), TextFormatFlags.WordBreak);
            return size.Height + label.Padding.Vertical;
        }
    }
}
