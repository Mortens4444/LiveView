using CameraApp.Services;
using CameraForms.Enums;
using CameraForms.Services;
using Database.Enums;
using Database.Services;
using LiveView.Core.Extensions;
using LiveView.Core.Services;
using LiveView.Core.Services.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.MessageBoxes.Exceptions;
using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace CameraApp
{
    public static class Program
    {
        public static ExceptionHandler ExceptionHandler { get; } = new ExceptionHandler();

        private static ILogger<ExceptionHandler> logger;

        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length == 1 && args[0] == VlcPluginCache.Argument)
            {
                Environment.ExitCode = VlcPluginCache.Write();
                return;
            }

            Run(args);
        }

        /// <summary>
        /// Shows one camera. Also the entry point of the 32-bit copies (Camera.VideoControl.exe, Camera.Sunell.exe): a camera that needs a 32-bit library
        /// (ActiveX video control, Sunell SDK) is shown by them when this process is 64-bit, see <see cref="X86CameraHost"/>.
        /// </summary>
        public static void Run(string[] args)
        {
            if (AppConfig.GetBoolean(Database.Constants.AttachDebugger))
            {
                Debugger.Launch();
            }
            var waitTime = AppConfig.GetInt32(Database.Constants.WaitAtStartup);
            Thread.Sleep(waitTime);

            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
            ExceptionHandler.CatchUnhandledExceptions();
            // LiveView reads this report when the process stops with an error, see ChildProcessErrorReport.
            AppDomain.CurrentDomain.UnhandledException += (sender, e) => ChildProcessErrorReport.Write(e.ExceptionObject as Exception);
            Console.WriteLine($"Camera app started with args: {String.Join(" ", args)}");

            try
            {
                ApplicationConfiguration.Initialize();

                InitializeStorage();

                var serviceProvider = ServiceProviderFactory.Create();
                if (DatabaseInitializer.IsInMemoryStorage)
                {
                    // This process has its own, empty in-memory storage: the displays and the permissions of the built-in groups are filled like in LiveView.
                    StartupDataInitializer.Initialize(serviceProvider);
                }

                logger = serviceProvider.GetRequiredService<ILogger<ExceptionHandler>>();
                ExceptionHandler.SetLogger(new ExceptionHandlerLogger(logger));

                var context = CameraLaunchContextParser.Parse(args, serviceProvider);
                if (X86CameraHost.IsNeeded(context.CameraMode))
                {
                    Console.WriteLine($"Camera mode {context.CameraMode} needs 32-bit libraries, it is shown by {X86CameraHost.GetHostExe(context.CameraMode)}.");
                    Environment.ExitCode = X86CameraHost.Run(context.CameraMode, args);
                    return;
                }

                // The SDK belongs to the process: also a camera started in a rectangle (by a 64-bit Sequence) needs it.
                var sunell = context.CameraMode == CameraMode.SunellCamera;
                if (sunell)
                {
                    SunellSdk.Init();
                }

                var factory = new CameraWindowFactory();
                using (var form = factory.Create(context) ?? throw new NotSupportedException($"The camera mode '{context.CameraMode}' cannot be shown in full screen. Choose another full screen mode in the camera properties."))
                {
                    // In a rectangle of a Sequence grid: stays above the Sequence window (it is not its MDI child, it belongs to another process).
                    if (X86CameraHost.IsHosted && (context.StartType == StartType.StartCameraInRectangle || context.StartType == StartType.StartVideoSourceInRectangle))
                    {
                        form.TopMost = true;
                    }

                    Application.Run(form);
                }

                if (sunell)
                {
                    SunellSdk.Quit();
                }
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
        }

        /// <summary>
        /// Uses the same storage as the LiveView that started this process: the in-memory storage (cameras read from LiveView's file)
        /// when LiveView runs without a database, otherwise the database.
        /// </summary>
        private static void InitializeStorage()
        {
            if (DatabaseInitializer.IsInMemoryStorageRequested)
            {
                Console.WriteLine($"LiveView runs in in-memory mode, cameras are read from: {DatabaseInitializer.InMemoryStorageFilePath}");
                DatabaseInitializer.UseInMemoryStorage(readOnly: true);
                return;
            }

            if (!DatabaseInitializer.Initialize("LiveViewConnectionString"))
            {
                throw new InvalidOperationException("The 'LiveViewConnectionString' connection string is not configured (CameraApp.dll.config).");
            }
        }

        /// <summary>The error is always shown and reported to LiveView, even when it cannot be logged (e.g. the database is not available).</summary>
        private static void ReportError(Exception exception)
        {
            Environment.ExitCode = ChildProcessErrorReport.ErrorExitCode;
            Console.Error.WriteLine(exception);
            ChildProcessErrorReport.Write(exception);
            try
            {
                logger?.LogException(exception, "CameraApp start error.");
            }
            catch (Exception logException)
            {
                Console.Error.WriteLine(logException);
            }
            ExceptionBox.Show(exception);
        }
    }
}