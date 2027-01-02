using LiveView.Core.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Services.VideoServer
{
    /// <summary>Starts a window of <see cref="VideoWindows"/> in LiveView.VideoControl.exe, for a 64-bit LiveView.</summary>
    public static class VideoWindowProcess
    {
        public const string ExeName = "LiveView.VideoControl.exe";

        /// <summary>Returns when the window is closed.</summary>
        /// <param name="cancellationToken">Stops the program.</param>
        public static async Task RunAsync(string window, long userId, CancellationToken cancellationToken = default)
        {
            try
            {
                var startInfo = new ProcessStartInfo(Path.Combine(Application.StartupPath, ExeName)) { UseShellExecute = false, RedirectStandardInput = true };
                startInfo.ArgumentList.Add(window);
                startInfo.ArgumentList.Add(userId.ToString(CultureInfo.InvariantCulture));
                using (var process = Process.Start(startInfo))
                {
                    X86CameraHost.AddToJob(process);
                    var videoSources = Globals.VideoCaptureSources.Select(source => new Dictionary<string, string>(source.Value)).ToList();
                    MessageProtocol.Write(process.StandardInput.BaseStream, videoSources);
                    try
                    {
                        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(true);
                    }
                    catch (OperationCanceledException)
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is Win32Exception || ex is IOException || ex is InvalidOperationException)
            {
                Mtf.MessageBoxes.ErrorBox.Show("General error", $"{ExeName}: {ex.Message}");
            }
        }
    }
}
