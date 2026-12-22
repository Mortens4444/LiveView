using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Forms
{
    /// <summary>
    /// Asks for a password without showing it: the InputBox of Mtf.MessageBoxes shows what is typed.
    /// </summary>
    public sealed class PasswordInputForm : Form
    {
        private const int ContentWidth = 360;

        private readonly TextBox passwordTextBox;

        public PasswordInputForm(string title, string message)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            var messageLabel = new Label
            {
                Text = message,
                AutoSize = true,
                MaximumSize = new Size(ContentWidth, 0),
                Margin = new Padding(0, 0, 0, 8)
            };
            passwordTextBox = new TextBox
            {
                UseSystemPasswordChar = true,
                Width = ContentWidth,
                Margin = new Padding(0)
            };
            var okButton = new Button { Text = "OK", DialogResult = DialogResult.OK };
            var cancelButton = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
            var buttonPanel = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Width = ContentWidth,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(0, 12, 0, 0)
            };
            buttonPanel.Controls.Add(cancelButton);
            buttonPanel.Controls.Add(okButton);

            var layout = new TableLayoutPanel
            {
                ColumnCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Location = new Point(Padding.Left, Padding.Top)
            };
            layout.Controls.Add(messageLabel);
            layout.Controls.Add(passwordTextBox);
            layout.Controls.Add(buttonPanel);
            Controls.Add(layout);

            AcceptButton = okButton;
            CancelButton = cancelButton;
        }

        public string Password => passwordTextBox.Text;
    }
}
