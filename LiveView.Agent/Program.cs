using Database.Services;
using LiveView.Agent.Services;
using LiveView.Core.Interfaces;
using LiveView.Core.Services;
using LiveView.Core.Services.Logging;
using LiveView.Core.Services.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.Database;
using Mtf.MessageBoxes;
using Mtf.MessageBoxes.Exceptions;
using Mtf.Network;
using System;
using System.Globalization;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Agent
{
    class Program
    {
        private static readonly bool databaseInitialized;

        private static ILogger<ExceptionHandler> logger;

        private static LiveViewConnector liveViewConnector;

        private static ExceptionHandler ExceptionHandler { get; } = new ExceptionHandler();
        
        private static VncServer vncServer;

        private static VideoCaptureServer videoCaptureServer;

        private static ScreenCameras screenCameras;

        private static ScreenWebcams screenWebcams;

        private static VncSound vncSound;

        private static VideoCameras videoCameras;

        static Program()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            databaseInitialized = InitializeStorage();
        }

        /// <summary>The same storage as the one of the LiveView that started this agent. An agent started in another way uses its own connection string.</summary>
        private static bool InitializeStorage()
        {
            var connectionString = LocalAgent.TakeConnectionString();
            if (DatabaseInitializer.IsInMemoryStorageRequested)
            {
                DatabaseInitializer.UseInMemoryStorage(readOnly: true);
                return true;
            }

            if (!String.IsNullOrEmpty(connectionString))
            {
                DatabaseInitializer.InitializeWithConnectionString(connectionString);
                return true;
            }

            return DatabaseInitializer.Initialize("LiveViewConnectionString");
        }

        static void Main(string[] args)
        {
            if (!databaseInitialized)
            {
                return;
            }
            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;

            vncServer = Vnc.Start();

            ExceptionHandler.CatchUnhandledExceptions();
            var serviceProvider = ServiceProviderFactory.Create();
            //using (var serviceProvider = ServiceProviderFactory.Create())
            {
                try
                {
                    logger = serviceProvider.GetRequiredService<ILogger<ExceptionHandler>>();
                    ExceptionHandler.SetLogger(new ExceptionHandlerLogger(logger));

                    var liveViewConnectorLogger = serviceProvider.GetRequiredService<ILogger<LiveViewConnector>>();
                    var displayManager = serviceProvider.GetRequiredService<IDisplayManager>();
                    liveViewConnector = new LiveViewConnector(liveViewConnectorLogger, displayManager);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex);
                    Console.Error.WriteLine($"Used connection string: {DatabaseInitializer.ConnectionString}");
                    throw;
                }
            }

            Console.CancelKeyPress += (sender, e) => OnExit();
            Application.ApplicationExit += (sender, e) => OnExit();
            AppDomain.CurrentDomain.ProcessExit += (sender, e) => OnExit();

            ConsoleWindow.Hide();
            screenCameras = ScreenCameras.Start(logger);
            screenWebcams = ScreenWebcams.Start(logger);
            vncSound = VncSound.Start(Vnc.Password, logger);
            videoCameras = VideoCameras.Start(VideoCaptureServer.GetVideoFiles(), file => new VideoFileImageSource(file), logger);

            // The secret shared with LiveView: it protects the camera streams and the VNC password sent to LiveView.
            var cameraStreamPassword = AgentCameraStreamPassword.Read(logger);
            var protectedVncPassword = cameraStreamPassword != null && Vnc.Password != null
                ? SharedSecretProtector.Protect(Vnc.Password, cameraStreamPassword, SharedSecretProtector.VncPasswordPurpose)
                : String.Empty;

            try
            {
                videoCaptureServer = new VideoCaptureServer(serviceProvider);
                videoCaptureServer.StartAll(liveViewConnector, cameraStreamPassword);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                throw;
            }

            var serverIp = AppConfig.GetString(Database.Constants.LiveViewServerIpAddress);
            var serverPort = AppConfig.GetUInt16WithThrowOnError(Database.Constants.LiveViewServerListenerPort);
            if (serverPort != default)
            {
                Task.Run(() => liveViewConnector.ConnectAsync(serverIp, serverPort, vncServer.CommandServer.ListenerPortOfServer, protectedVncPassword, screenCameras, videoCameras, vncSound?.Port ?? 0, videoCaptureServer.CancellationTokenSource.Token)).Wait();
            }
            else
            {
                var message = $"{Database.Constants.LiveViewServerListenerPort} cannot be parsed as an ushort.";
                logger.LogError(message);
                ErrorBox.Show("General error", message);
            }
        }

        private static void OnExit()
        {
            screenCameras?.Dispose();
            screenWebcams?.Dispose();
            vncSound?.Dispose();
            videoCameras?.Dispose();
            videoCaptureServer.Dispose();
            liveViewConnector.Disconnect();
            Application.Exit();
        }
    }
}