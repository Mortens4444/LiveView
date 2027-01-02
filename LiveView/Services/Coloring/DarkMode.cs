using Database.Enums;
using Database.Interfaces;
using Mtf.Controls;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Services.Coloring
{
    /// <summary>
    /// The dark look of the windows. Windows Forms draws the system colors dark; here are the colors that are fixed in the code.
    /// It is chosen when LiveView starts, because the open windows do not follow a change completely.
    /// </summary>
    public static class DarkMode
    {
        private const float LightestDarkBrightness = 0.6F;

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

                case LinkLabel linkLabel:
                    linkLabel.LinkColor = Color.LightSkyBlue;
                    linkLabel.VisitedLinkColor = Color.Plum;
                    break;
            }

            if (!(control is PictureBox) && IsLightGray(control.BackColor))
            {
                control.BackColor = control is ListView || control is TreeView || control is TextBoxBase ? SystemColors.Window : SystemColors.Control;
                control.ForeColor = SystemColors.ControlText;
            }

            foreach (Control child in control.Controls)
            {
                Colorize(child);
            }
        }

        private static bool IsLightGray(Color color)
        {
            return !color.IsSystemColor && color.A == Byte.MaxValue && color.R == color.G && color.G == color.B && color.GetBrightness() > LightestDarkBrightness;
        }
    }
}
