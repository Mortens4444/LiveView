using LiveView.Core.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;

namespace LiveView.VideoControl
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] arguments)
        {
            if (arguments.Length == 1 && arguments[0] == "server")
            {
                return VideoServerQuery.Run();
            }

            if (arguments.Length == 2 && (arguments[0] == VideoWindows.Grid || arguments[0] == VideoWindows.Synchron || arguments[0] == VideoWindows.Motion)
                && Int32.TryParse(arguments[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
            {
                var videoSources = Console.IsInputRedirected ? MessageProtocol.Read<List<Dictionary<string, string>>>(Console.OpenStandardInput()) : null;
                return VideoWindows.Run(arguments[0], userId, videoSources);
            }

            Console.Error.WriteLine("Usage: LiveView.VideoControl server | grid|synchron|motion <user id>");
            return 1;
        }
    }
}
