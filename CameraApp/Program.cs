using CameraApp.Services;
using CameraForms.Enums;
using Database.Enums;
using Database.Services;
using LiveView.Core.Extensions;
using LiveView.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.Controls.Video.Sunell.IPR67;
using Mtf.Controls.Video.Sunell.IPR67.SunellSdk;
using Mtf.MessageBoxes;
using Mtf.MessageBoxes.Exceptions;
using System;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace CameraApp
{
    internal static class Program
    {
        public static ExceptionHandler ExceptionHandler { get; } = new ExceptionHandler();

        private static ILogger<ExceptionHandler> logger;

        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        private static void Main(string[] args)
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
#if NETFRAMEWORK
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
#else
                ApplicationConfiguration.Initialize();
#endif

                InitializeStorage();

                var serviceProvider = ServiceProviderFactory.Create();
                if (DatabaseInitializer.IsInMemoryStorage)
                {
                    // This process has its own, empty in-memory storage: the displays and the permissions of the built-in groups are filled like in LiveView.
                    StartupDataInitializer.Initialize(serviceProvider);
                }

                logger = serviceProvider.GetRequiredService<ILogger<ExceptionHandler>>();
                ExceptionHandler.SetLogger(logger);

                var context = CameraLaunchContextParser.Parse(args, serviceProvider);
                if (context.CameraMode == CameraMode.SunellCamera && (context.StartType != StartType.StartCameraInRectangle && context.StartType != StartType.StartVideoSourceInRectangle))
                {
                    SunellVideoWindow.SdkInit();
                }

                var factory = new CameraWindowFactory();
                using (var form = factory.Create(context) ?? throw new NotSupportedException($"The camera mode '{context.CameraMode}' cannot be shown in full screen. Choose another full screen mode in the camera properties."))
                {
                    Application.Run(form);
                }

                if (context.CameraMode == CameraMode.SunellCamera && (context.StartType != StartType.StartCameraInRectangle && context.StartType != StartType.StartVideoSourceInRectangle))
                {
                    SunellVideoWindow.SdkQuit();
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
            ErrorBox.Show(exception);
        }
    }
}