using Database.Enums;
using Database.Interfaces;
using Mtf.Controls;
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiveView.Services.Coloring
{
    /// <summary>
    /// The dark look of the windows. Windows Forms draws the system colors dark; here are the colors that are fixed in the code.
    /// It is chosen when LiveView starts, because the open windows do not follow a change completely.
    /// </summary>
    public static class DarkMode
    {
        /// <summary>A color is pale (white, silver, alice blue...) when each of its parts is at least this.</summary>
        private const int PaleColorPart = 180;

        private static readonly Color RowColor = Color.FromArgb(40, 40, 40);
        private static readonly Color AlternatingRowColor = Color.FromArgb(52, 60, 68);

        public static bool IsOn => Application.IsDarkModeEnabled;

        /// <summary>Before the first window. Nobody is logged in yet: it is the choice of the last user.</summary>
        public static void Start(IGeneralOptionsRepository generalOptionsRepository)
        {
            ArgumentNullException.ThrowIfNull(generalOptionsRepository);
            Application.SetColorMode(generalOptionsRepository.Get(Setting.DarkMode, true) ? SystemColorMode.Dark : SystemColorMode.Classic);
        }

        /// <summary>A text color with a meaning (e.g. an error): the dark colors cannot be read on a dark window.</summary>
        public static Color GetTextColor(Color color, Color colorInDarkMode) => IsOn ? colorInDarkMode : color;

        /// <summary>Replaces the light colors of the designer. The colors with a meaning and the pictures stay.</summary>
        public static void Colorize(Control control)
        {
            ArgumentNullException.ThrowIfNull(control);
            switch (control)
            {
                case MtfListView listView:
                    listView.AlternatingColorEven = AlternatingRowColor;
                    listView.AlternatingColorOdd = RowColor;
                    listView.AlternatingPairColorEven = Color.FromArgb(24, 84, 80);
                    listView.AlternatingPairColorOdd = Color.FromArgb(40, 70, 72);
                    listView.SameItemsColorEven = Color.FromArgb(128, 70, 0);
                    listView.SameItemsColorOdd = Color.FromArgb(112, 64, 48);
                    DarkListViewHeader.Attach(listView);
                    break;

                case ComboBox comboBox:
                    // Windows Forms leaves those of a tab page with visual styles light.
                    comboBox.HandleCreated += (sender, e) => comboBox.BeginInvoke(new Action(() => SetDarkTheme(comboBox)));
                    if (comboBox.IsHandleCreated)
                    {
                        SetDarkTheme(comboBox);
                    }

                    break;

                case LinkLabel linkLabel:
                    linkLabel.LinkColor = Color.LightSkyBlue;
                    linkLabel.VisitedLinkColor = Color.Plum;
                    break;
            }

            if (!(control is PictureBox) && IsPale(control.BackColor))
            {
                control.BackColor = control is ListView || control is TreeView || control is TextBoxBase ? SystemColors.Window : SystemColors.Control;
                control.ForeColor = SystemColors.ControlText;
                if (control is ButtonBase button)
                {
                    button.UseVisualStyleBackColor = true;
                }
            }

            foreach (Control child in control.Controls)
            {
                Colorize(child);
            }
        }

        private static void SetDarkTheme(ComboBox comboBox)
        {
            _ = SetWindowTheme(comboBox.Handle, "DarkMode_CFD", null);
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int SetWindowTheme(IntPtr window, string application, string idList);

        private static bool IsPale(Color color)
        {
            return !color.IsSystemColor && color.A == Byte.MaxValue && Math.Min(color.R, Math.Min(color.G, color.B)) >= PaleColorPart;
        }
    }
}
