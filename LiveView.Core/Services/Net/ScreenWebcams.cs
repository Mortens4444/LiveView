using Database.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Mtf.Network.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// The screens of this computer as webcams of Windows 11 ("LiveView screen 1"), which Teams, the browsers and the other applications of this user can
    /// choose. They exist while the agent runs. The webcam itself is LiveView.Webcam.dll, which the installer registers. Off by default.
    /// </summary>
    public sealed class ScreenWebcams : IDisposable
    {
        private const string All = "all";
        private const int WindowsElevenBuild = 22000;

        /// <summary>The webcam has this width (FrameReader::Width), a bigger picture would only be made smaller there.</summary>
        private const int WebcamWidth = 1920;
        private const int Fps = 10;

        /// <summary>The class in LiveView.Webcam\Activator.h.</summary>
        private const string ComponentKey = @"CLSID\{7E1C5B1B-6C0A-4B7E-8E57-2D8E5A7E9A34}\InprocServer32";

        private readonly object sync = new object();
        private readonly List<WebcamPipe> pipes = new List<WebcamPipe>();
        private readonly List<IntPtr> webcams = new List<IntPtr>();
        private bool disposed;

        private ScreenWebcams()
        {
        }

        /// <summary>Starts them with the settings of the configuration file. Null when it is off, or cannot be started (the reason is in the log).</summary>
        public static ScreenWebcams Start(ILogger logger)
        {
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            var setting = AppConfig.GetString(Database.Constants.ScreenCamerasWebcams);
            if (String.IsNullOrWhiteSpace(setting))
            {
                return null;
            }
            if (!TryParse(setting, out var screens))
            {
                logger.LogError($"{Database.Constants.ScreenCamerasWebcams} is wrong: '{setting}'. The numbers of the screens and \"{All}\" are needed, separated by semicolons.");
                return null;
            }
            if (Environment.OSVersion.Version.Build < WindowsElevenBuild)
            {
                logger.LogError("The screens can be webcams only on Windows 11.");
                return null;
            }
            if (!IsComponentRegistered())
            {
                logger.LogError("The screens cannot be webcams: LiveView.Webcam.dll is not registered. The installer of LiveView registers it.");
                return null;
            }

            var result = new ScreenWebcams();

            // In the background: Windows may need seconds to add a webcam.
            _ = Task.Run(() =>
            {
                foreach (var screen in screens)
                {
                    result.Add(screen, logger);
                }
            });
            return result;
        }

        /// <param name="screens">The numbers of the screens; null is every screen in one picture.</param>
        internal static bool TryParse(string setting, out List<int?> screens)
        {
            screens = new List<int?>();
            foreach (var item in setting.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int? screen = null;
                if (!item.Equals(All, StringComparison.OrdinalIgnoreCase))
                {
                    if (!Int32.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                    {
                        return false;
                    }
                    screen = number;
                }
                if (!screens.Contains(screen))
                {
                    screens.Add(screen);
                }
            }
            return screens.Count > 0;
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                foreach (var webcam in webcams)
                {
                    _ = LiveViewWebcamStop(webcam);
                }
                foreach (var pipe in pipes)
                {
                    pipe.Dispose();
                }
            }
        }

        private static bool IsComponentRegistered()
        {
            using (var classes = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, RegistryView.Registry64))
            using (var key = classes.OpenSubKey(ComponentKey))
            {
                return key != null;
            }
        }

        private void Add(int? screen, ILogger logger)
        {
            var name = screen.HasValue ? $"LiveView screen {screen}" : "LiveView screens";
            WebcamPipe pipe = null;
            try
            {
                lock (sync)
                {
                    if (disposed)
                    {
                        return;
                    }

                    pipe = new WebcamPipe(new ScreenCameraImageSource(screen) { MaxWidth = WebcamWidth }, Fps, logger);
                    pipe.Start();
                    Marshal.ThrowExceptionForHR(LiveViewWebcamStart(name, pipe.FullName, out var webcam));
                    webcams.Add(webcam);
                    pipes.Add(pipe);
                }
                logger.LogInformation($"Webcam '{name}' is added to Windows.");
            }
            catch (Exception ex)
            {
                pipe?.Dispose();
                logger.LogError(ex, $"Webcam '{name}' cannot be added to Windows: {ex.Message}");
            }
        }

        [DllImport("LiveView.Webcam.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
        private static extern int LiveViewWebcamStart(string name, string pipeName, out IntPtr webcam);

        [DllImport("LiveView.Webcam.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
        private static extern int LiveViewWebcamStop(IntPtr webcam);
    }
}
