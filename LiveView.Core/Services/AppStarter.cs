using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace LiveView.Core.Services
{
    public static class AppStarter
    {
        public static Process Start(string path, string arguments = "", ILogger logger = null)
        {
            var processStartInfo = new ProcessStartInfo
            {
                FileName = path,
                Arguments = arguments,
                UseShellExecute = true
            };
            return Start(path, processStartInfo, arguments, logger);
        }

        public static Process StartWithRedirect(string path, string arguments = "", ILogger logger = null)
        {
            var processStartInfo = new ProcessStartInfo
            {
                FileName = path,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            return Start(path, processStartInfo, arguments, logger);
        }

        private static Process Start(string path, ProcessStartInfo processStartInfo, string arguments, ILogger logger)
        {
            try
            {
                if (String.IsNullOrWhiteSpace(path))
                {
                    throw new ArgumentException("The path cannot be null or empty.", nameof(path));
                }

                if (!File.Exists(path))
                {
                    path = Path.Combine(Application.StartupPath, path);
                }
                if (!File.Exists(path))
                {
                    throw new FileNotFoundException($"The file '{path}' does not exist.");
                }

                processStartInfo.FileName = path;
                return Process.Start(processStartInfo);
            }
            catch (Exception ex)
            {
                logger?.LogError(ex, "Application start failed.");
                ExceptionBox.Show(ex);
                return null;
            }
        }
    }
}
