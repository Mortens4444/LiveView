using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiveView.Services.Coloring
{
    /// <summary>Draws the column header of a list dark: Windows draws that of a list with own drawing (MtfListView) white in the dark mode too.</summary>
    public sealed class DarkListViewHeader : NativeWindow
    {
        private const int WM_PAINT = 0x000F;
        private const int WM_PRINTCLIENT = 0x0318;
        private const int LVM_GETHEADER = 0x101F;
        private const int TextMargin = 6;

        public static readonly Color Background = Color.FromArgb(56, 56, 56);
        private static readonly Color Line = Color.FromArgb(90, 90, 90);

        private readonly ListView listView;

        private DarkListViewHeader(ListView listView)
        {
            this.listView = listView;
        }

        /// <summary>
        /// The header belongs to the window handle of the list: a list that gets a new one gets a new header too.
        /// The header is made with the first column, after the HandleCreated event.
        /// </summary>
        public static void Attach(ListView listView)
        {
            ArgumentNullException.ThrowIfNull(listView);

            // The event handler keeps the object: nothing else refers to a NativeWindow, the garbage collector would take it from the header.
            var darkHeader = new DarkListViewHeader(listView);
            listView.HandleCreated += (sender, e) => listView.BeginInvoke(new Action(darkHeader.AttachToHeader));
            if (listView.IsHandleCreated)
            {
                darkHeader.AttachToHeader();
            }
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_PAINT)
            {
                using (var graphics = Graphics.FromHwnd(Handle))
                {
                    Draw(graphics);
                }
            }
            else if (m.Msg == WM_PRINTCLIENT)
            {
                using (var graphics = Graphics.FromHdc(m.WParam))
                {
                    Draw(graphics);
                }
            }
        }

        private void AttachToHeader()
        {
            var header = SendMessage(listView.Handle, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
            if (header != IntPtr.Zero && header != Handle)
            {
                ReleaseHandle();
                AssignHandle(header);
                _ = InvalidateRect(header, IntPtr.Zero, true);
            }
        }

        private void Draw(Graphics graphics)
        {
            if (!GetClientRect(Handle, out var client))
            {
                return;
            }

            using (var background = new SolidBrush(Background))
            using (var line = new Pen(Line))
            {
                graphics.FillRectangle(background, 0, 0, client.Right, client.Bottom);
                var left = 0;
                foreach (var column in listView.Columns.Cast<ColumnHeader>().OrderBy(column => column.DisplayIndex))
                {
                    var bounds = new Rectangle(left + TextMargin, 0, Math.Max(0, column.Width - (2 * TextMargin)), client.Bottom);
                    TextRenderer.DrawText(graphics, column.Text, listView.Font, bounds, Color.White, GetAlignment(column.TextAlign) | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    left += column.Width;
                    graphics.DrawLine(line, left - 1, 0, left - 1, client.Bottom);
                }
            }
        }

        private static TextFormatFlags GetAlignment(HorizontalAlignment alignment)
        {
            switch (alignment)
            {
                case HorizontalAlignment.Right:
                    return TextFormatFlags.Right;

                case HorizontalAlignment.Center:
                    return TextFormatFlags.HorizontalCenter;

                default:
                    return TextFormatFlags.Left;
            }
        }

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetClientRect(IntPtr window, out NativeRectangle rectangle);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool InvalidateRect(IntPtr window, IntPtr rectangle, [MarshalAs(UnmanagedType.Bool)] bool erase);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRectangle
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
    }
}
