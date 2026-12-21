using Database.Interfaces;
using Database.Models;
using Database.Repositories;
using Database.Services;
using LiveView.Core.Services.Logging;
using LiveView.Core.Services.MotionRecording;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;
using System;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recorder
{
    /// <summary>
    /// The work of the service: connects to the database (or reads the cameras of a LiveView running without one), starts the
    /// <see cref="CameraStreamServer"/> and the <see cref="MotionRecordingService"/>, publishes its address (<see cref="RecorderRegistration"/>)
    /// every 30 seconds, and reloads the cameras and the settings when LiveView asks for it (POST /reload), when its config file changes,
    /// and every 30 seconds (a camera changed elsewhere, e.g. through the web API). Nothing needs a restart.
    /// </summary>
    internal sealed class RecorderWorker : BackgroundService
    {
        public const string PortKey = "Recorder.Port";
        public const string PublicAddressKey = "Recorder.PublicAddress";
        public const string InMemoryStorageFileKey = "Recorder.InMemoryStorageFile";
        public const int DefaultPort = 4445;

        private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan DatabaseRetryInterval = TimeSpan.FromSeconds(30);

        private readonly ILogger<RecorderWorker> hostLogger;
        private readonly SemaphoreSlim reloadSignal = new SemaphoreSlim(0);

        public RecorderWorker(ILogger<RecorderWorker> hostLogger)
        {
            this.hostLogger = hostLogger ?? throw new ArgumentNullException(nameof(hostLogger));
        }

        /// <summary>%ProgramData%\Sziltech\LiveView\Logs: the log of the service can be found without LiveView.</summary>
        public static string LogFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Sziltech", "LiveView", "Logs");

        public override void Dispose()
        {
            reloadSignal.Dispose();
            base.Dispose();
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await RunAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Stopped.
            }
            catch (Exception ex)
            {
                hostLogger.LogCritical(ex, "LiveView.Recorder stopped because of an error.");
                throw;
            }
        }

        private async Task RunAsync(CancellationToken stoppingToken)
        {
            var inMemoryFile = await InitializeStorageAsync(stoppingToken).ConfigureAwait(false);
            var inMemory = inMemoryFile != null;

            var services = new ServiceCollection();
            ServiceProviderFactoryHelper.RegisterRepositories(services);
            services.AddSingleton<PermissionManager<User>>();
            LogServiceProviderFactoryHelper.RegisterLogServices(services, LogFolder);
            using (var provider = services.BuildServiceProvider())
            {
                var logger = provider.GetRequiredService<ILogger<RecorderWorker>>();
                logger.LogInformation(inMemory
                    ? $"LiveView.Recorder started without a database, with the cameras of {inMemoryFile}."
                    : "LiveView.Recorder started.");

                using (var identity = RecorderIdentity.LoadOrCreate(RecorderIdentity.DefaultFilePath, logger))
                using (var server = new CameraStreamServer(identity.Certificate, identity.AccessKey, logger, IPAddress.Any, AppConfig.GetInt32(PortKey, DefaultPort)))
                using (var recording = new MotionRecordingService(provider.GetRequiredService<ICameraRepository>(), options => new MtfMotionMeter(options), logger, ReadOptions, server))
                using (var configWatcher = Watch(GetConfigFile()))
                using (var camerasWatcher = inMemory ? Watch(inMemoryFile) : null)
                {
                    server.StatusProvider = recording.GetStatusJson;
                    server.ReloadRequested += (sender, e) => RequestReload();
                    server.Start();
                    recording.Start();

                    var registration = new RecorderRegistration(inMemory ? null : () => provider.GetRequiredService<IRecorderRepository>(), logger);
                    var endpoint = new RecorderEndpoint
                    {
                        MachineName = Environment.MachineName,
                        Address = GetPublicAddress(),
                        Port = server.Port,
                        CertificateHash = server.CertificateHash,
                        AccessKey = identity.AccessKey
                    };
                    logger.LogInformation($"The camera windows reach the recorder at {endpoint.BaseUrl}.");

                    while (!stoppingToken.IsCancellationRequested)
                    {
                        registration.Publish(endpoint);
                        _ = await reloadSignal.WaitAsync(HeartbeatInterval, stoppingToken).ConfigureAwait(false);
                        DrainReloadSignal();
                        try
                        {
                            if (inMemory)
                            {
                                DatabaseInitializer.ReloadInMemoryStorage();
                            }

                            _ = recording.Reload();
                        }
                        catch (Exception ex) when (!(ex is OperationCanceledException))
                        {
                            // E.g. the database is not reachable for a while: the streams go on with the cameras they have.
                            logger.LogError($"The cameras cannot be read again: {ex.GetBaseException().Message}");
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Connects to the database; returns null then. When it is not available and Recorder.InMemoryStorageFile names an existing file (the cameras of a
        /// LiveView that runs without a database), that file is used and returned. Otherwise it waits for the database.
        /// </summary>
        private async Task<string> InitializeStorageAsync(CancellationToken stoppingToken)
        {
            string lastReason = null;
            while (true)
            {
                string reason;
                try
                {
                    if (DatabaseInitializer.Initialize("LiveViewConnectionString"))
                    {
                        _ = new CameraRepository().SelectAll().Count();
                        if (lastReason != null)
                        {
                            hostLogger.LogInformation("The database is available.");
                        }
                        return null;
                    }

                    reason = "the 'LiveViewConnectionString' connection string is not configured";
                }
                catch (Exception ex)
                {
                    reason = ex.GetBaseException().Message;
                }

                var file = AppConfig.GetString(InMemoryStorageFileKey);
                if (!String.IsNullOrWhiteSpace(file))
                {
                    file = Environment.ExpandEnvironmentVariables(file.Trim());
                    if (File.Exists(file))
                    {
                        hostLogger.LogWarning($"The database is not available ({reason}), the cameras are read from {file}.");
                        DatabaseInitializer.UseInMemoryStorage(file, true);
                        return file;
                    }
                }

                if (reason != lastReason)
                {
                    hostLogger.LogError($"The database is not available ({reason}). It is tried again every {DatabaseRetryInterval.TotalSeconds:0} seconds.");
                    lastReason = reason;
                }

                await Task.Delay(DatabaseRetryInterval, stoppingToken).ConfigureAwait(false);
            }
        }

        /// <summary>The config is read again at every reload, so a changed setting needs no restart.</summary>
        private static MotionRecordingOptions ReadOptions()
        {
            ConfigurationManager.RefreshSection("appSettings");
            return MotionRecordingOptions.FromConfig();
        }

        private static string GetPublicAddress()
        {
            var address = AppConfig.GetString(PublicAddressKey);
            return String.IsNullOrWhiteSpace(address) ? Dns.GetHostName() : address.Trim();
        }

        private static string GetConfigFile()
        {
            return typeof(RecorderWorker).Assembly.Location + ".config";
        }

        private void RequestReload()
        {
            _ = reloadSignal.Release();
        }

        private void DrainReloadSignal()
        {
            while (reloadSignal.Wait(0))
            {
            }
        }

        /// <summary>A change of the file asks for a reload. Null when the folder does not exist.</summary>
        private FileSystemWatcher Watch(string path)
        {
            var folder = Path.GetDirectoryName(path);
            if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                return null;
            }

            var watcher = new FileSystemWatcher(folder, Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
            };
            watcher.Changed += (sender, e) => RequestReload();
            watcher.Created += (sender, e) => RequestReload();
            watcher.Renamed += (sender, e) => RequestReload();
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
    }
}
