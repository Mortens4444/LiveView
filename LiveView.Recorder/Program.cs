using LiveView.Recording;
using LiveView.Recording.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using System;
using System.IO;

namespace LiveView.Recorder
{
    /// <summary>
    /// LiveView.Recorder: records the motion of the cameras of its settings file (recorder.json) and serves their MJPEG streams to the camera windows
    /// of every LiveView. It runs as the Windows service LiveViewRecorder, as the systemd service liveview-recorder on Linux, or in a console.
    /// </summary>
    internal static class Program
    {
        public const string ServiceName = "LiveViewRecorder";

        private const string Usage =
            "LiveView.Recorder [--console] [--config <recorder.json>]\n" +
            "  Records the motion of the cameras of recorder.json and serves their streams to LiveView.\n" +
            "  Windows: it runs as the service " + ServiceName + "; --console runs it here (stop with Ctrl+C).\n" +
            "  Linux: it runs as the systemd service liveview-recorder, or here.\n" +
            "  --config: another settings file than the default one.";

        private static int Main(string[] args)
        {
            // Started by the recorder itself, see KinectProcess.
            if (args.Length == 1 && args[0] == KinectProcess.Argument)
            {
                return KinectProcess.Run();
            }

            var console = false;
            string settingsFile = null;
            for (var i = 0; i < args.Length; i++)
            {
                switch (args[i].ToLowerInvariant())
                {
                    case "--console":
                        console = true;
                        break;
                    case "--config" when i + 1 < args.Length:
                        settingsFile = Path.GetFullPath(args[++i]);
                        break;
                    case "--help":
                    case "-h":
                    case "/?":
                        Console.WriteLine(Usage);
                        return 0;
                    default:
                        Console.Error.WriteLine($"Unknown argument: {args[i]}{Environment.NewLine}{Usage}");
                        return 2;
                }
            }

            // On Windows only the service runs by itself, a double click on the exe does not start a second recorder.
            if (OperatingSystem.IsWindows() && !console && !WindowsServiceHelpers.IsWindowsService())
            {
                Console.WriteLine(Usage);
                return 1;
            }

            var paths = RecorderPaths.Create(settingsFile);
            var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = Array.Empty<string>(), ContentRootPath = AppContext.BaseDirectory });
            builder.Services.AddWindowsService(options => options.ServiceName = ServiceName);
            builder.Services.AddSystemd();
            builder.Services.AddSingleton(paths);
            builder.Services.AddHostedService<RecorderWorker>();
            builder.Logging.AddProvider(new FileLoggerProvider(GetLogFolder(paths), "LiveView.Recorder"));
            builder.Build().Run();
            return 0;
        }

        /// <summary>The LogFolder of the settings, when the file can be read already; otherwise the default folder of the platform.</summary>
        private static string GetLogFolder(RecorderPaths paths)
        {
            try
            {
                var folder = File.Exists(paths.SettingsFile) ? RecorderSettings.Load(paths.SettingsFile).LogFolder : null;
                return String.IsNullOrWhiteSpace(folder) ? paths.DefaultLogFolder : folder.Trim();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return paths.DefaultLogFolder;
            }
        }
    }
}
