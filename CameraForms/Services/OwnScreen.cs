using LiveView.Core.Services;
using Mtf.Network.Models;
using System;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace CameraForms.Services
{
    /// <summary>
    /// A full screen window that shows the screen it covers would only see itself: black, or itself again and again. Such a window is left out of the pictures
    /// of the screen, so the camera shows what is behind it.
    /// </summary>
    public static class OwnScreen
    {
        /// <param name="url">The stream of the camera, see ScreenCameras: http://address:port/screen/1 or http://address:port/screens.</param>
        public static void HideFromItsCamera(Form form, string url, Rectangle bounds)
        {
            if (form != null && IsShownBy(url, Screen.FromRectangle(bounds).DeviceName))
            {
                _ = WinAPI.SetWindowDisplayAffinity(form.Handle, WinAPI.WDA_EXCLUDEFROMCAPTURE);
            }
        }

        /// <summary>Whether the camera shows the given screen (e.g. \\.\DISPLAY1) of this computer.</summary>
        public static bool IsShownBy(string url, string screenDeviceName)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !IsThisComputer(uri.Host))
            {
                return false;
            }

            var screen = Regex.Match(uri.AbsolutePath, "^/(screens|screen/(?<number>[0-9]+))/?$", RegexOptions.IgnoreCase);
            return screen.Success && (!screen.Groups["number"].Success
                || screen.Groups["number"].Value == new ScreenInfo(screenDeviceName, Rectangle.Empty, false).Number.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        private static bool IsThisComputer(string host)
        {
            if (!IPAddress.TryParse(host, out var address))
            {
                return String.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) || String.Equals(host, Dns.GetHostName(), StringComparison.OrdinalIgnoreCase);
            }

            return IPAddress.IsLoopback(address) || Dns.GetHostAddresses(Dns.GetHostName()).Contains(address);
        }
    }
}
