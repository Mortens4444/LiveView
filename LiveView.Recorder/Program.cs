using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using System;
using System.Linq;

namespace LiveView.Recorder
{
    /// <summary>
    /// LiveView.Recorder: the Windows service (LiveViewRecorder) that records the motion of the cameras and serves their MJPEG streams to the
    /// camera windows of every LiveView, independently of LiveView. "--console" runs it in a console window (for testing; stop with Ctrl+C).
    /// </summary>
    internal static class Program
    {
        public const string ServiceName = "LiveViewRecorder";

        private static int Main(string[] args)
        {
            var console = args.Any(argument => String.Equals(argument, "--console", StringComparison.OrdinalIgnoreCase));
            if (!console && !WindowsServiceHelpers.IsWindowsService())
            {
                Console.WriteLine($"LiveView.Recorder runs as the Windows service {ServiceName}. Start it with --console to run it here.");
                return 1;
            }

            var builder = Host.CreateApplicationBuilder(args);
            builder.Services.AddWindowsService(options => options.ServiceName = ServiceName);
            builder.Services.AddHostedService<RecorderWorker>();
            builder.Build().Run();
            return 0;
        }
    }
}
