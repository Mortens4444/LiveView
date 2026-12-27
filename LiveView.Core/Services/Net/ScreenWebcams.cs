using Database.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Mtf.Network.Interfaces;
using Mtf.Network.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// The screens and programs of this computer as webcams of Windows 11 ("LiveView screen 1", "LiveView notepad"), which Teams, the browsers and the other applications of this user can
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
            if (!TryParse(setting, out var names))
            {
                logger.LogError($"{Database.Constants.ScreenCamerasWebcams} is wrong: '{setting}'. The numbers of the screens, \"{All}\" and programs (e.g. {SharedPrograms.Prefix}notepad) are needed, separated by semicolons.");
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
                foreach (var name in names)
                {
                    result.Add(name, logger);
                }
            });
            return result;
        }

        /// <param name="names">The number of a screen, "all", or program/ and the name of a program. A process id is not accepted: it is another one at every start.</param>
        internal static bool TryParse(string setting, out List<string> names)
        {
            names = new List<string>();
            foreach (var item in setting.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string name;
                if (item.Equals(All, StringComparison.OrdinalIgnoreCase))
                {
                    name = All;
                }
                else if (Int32.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    name = number.ToString(CultureInfo.InvariantCulture);
                }
                else if (TryGetProgram(item, out var program) && !SharedPrograms.TryGetProcessId(program, out _))
                {
                    name = SharedPrograms.Prefix + program;
                }
                else
                {
                    return false;
                }

                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(name);
                }
            }
            return names.Count > 0;
        }

        private static bool TryGetProgram(string name, out string program)
        {
            program = name.StartsWith(SharedPrograms.Prefix, StringComparison.OrdinalIgnoreCase) ? ProgramWindows.RemoveExtension(name.Substring(SharedPrograms.Prefix.Length).Trim()) : String.Empty;
            return program.Length > 0;
        }

        /// <param name="title">The name of the webcam in Windows.</param>
        private static IImageSource CreateSource(string name, out string title)
        {
            if (TryGetProgram(name, out var program))
            {
                title = $"LiveView {program}";
                return new ProgramWindowImageSource(program) { MaxWidth = WebcamWidth };
            }

            int? screen = name == All ? null : Int32.Parse(name, CultureInfo.InvariantCulture);
            title = screen.HasValue ? $"LiveView screen {screen}" : "LiveView screens";
            return new ScreenCameraImageSource(screen) { MaxWidth = WebcamWidth };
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

        private void Add(string name, ILogger logger)
        {
            var source = CreateSource(name, out var title);
            WebcamPipe pipe = null;
            try
            {
                lock (sync)
                {
                    if (disposed)
                    {
                        return;
                    }

                    pipe = new WebcamPipe(source, Fps, logger);
                    pipe.Start();
                    Marshal.ThrowExceptionForHR(LiveViewWebcamStart(title, pipe.FullName, out var webcam));
                    webcams.Add(webcam);
                    pipes.Add(pipe);
                }
                logger.LogInformation($"Webcam '{title}' is added to Windows.");
            }
            catch (Exception ex)
            {
                pipe?.Dispose();
                logger.LogError(ex, $"Webcam '{title}' cannot be added to Windows: {ex.Message}");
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
