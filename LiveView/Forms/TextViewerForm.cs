using Mtf.LanguageService;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Forms
{
    /// <summary>
    /// Shows a long, multiline text (e.g. a log entry with a stack trace) wrapped at the edge of the window; it can be scrolled, selected and copied. Closes with Esc.
    /// </summary>
    public sealed class TextViewerForm : Form
    {
        public TextViewerForm(string title, string text)
        {
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1000, 500);
            MinimumSize = new Size(400, 200);
            MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;

            var textBox = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                WordWrap = true,
                ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.Fill,
                BackColor = SystemColors.Window,
                ForeColor = SystemColors.WindowText,
                Font = new Font(FontFamily.GenericMonospace, 9F),
                Text = text?.ReplaceLineEndings() ?? String.Empty // The TextBox breaks the line only at \r\n.
            };
            var closeButton = new Button { Text = Lng.Elem("Close"), DialogResult = DialogResult.Cancel, AutoSize = true };
            var buttonPanel = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Bottom,
                AutoSize = true,
                Padding = new Padding(4)
            };
            buttonPanel.Controls.Add(closeButton);

            Controls.Add(textBox);
            Controls.Add(buttonPanel);

            CancelButton = closeButton;
            ActiveControl = closeButton; // A focused TextBox would show its whole text selected.
            Disposed += (sender, e) => textBox.Font.Dispose();
        }
    }
}
