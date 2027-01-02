using LiveView.Recording;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recorder
{
    /// <summary>
    /// The work of the service: reads its settings (recorder.json), starts the <see cref="CameraStreamServer"/> and the <see cref="MotionRecordingService"/>,
    /// writes its registration file (LiveView finds it there) every 30 seconds, and applies the settings again when the file changes
    /// (or when a client asks for it with POST /reload). Nothing needs a restart, except a change of the port.
    /// </summary>
    internal sealed class RecorderWorker : BackgroundService
    {
        private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);

        /// <summary>The file is read this long after its last change: an editor may save it in several steps.</summary>
        private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(500);

        private readonly ILogger<RecorderWorker> logger;
        private readonly RecorderPaths paths;
        private readonly SemaphoreSlim reloadSignal = new SemaphoreSlim(0);
        private readonly object changeLock = new object();
        private string lastSettingsError;
        private string lastRegistrationError;

        public RecorderWorker(ILogger<RecorderWorker> logger, RecorderPaths paths)
        {
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.paths = paths ?? throw new ArgumentNullException(nameof(paths));
        }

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
                logger.LogCritical(ex, "LiveView.Recorder stopped because of an error.");
                throw;
            }
        }

        private async Task RunAsync(CancellationToken stoppingToken)
        {
            logger.LogInformation($"LiveView.Recorder {typeof(RecorderWorker).Assembly.GetName().Version} started, settings: {paths.SettingsFile}.");
            using (var settingsWatcher = Watch(paths.SettingsFile))
            {
                var settings = await LoadFirstSettingsAsync(stoppingToken).ConfigureAwait(false);
                using (var identity = RecorderIdentity.LoadOrCreate(paths.IdentityFile, logger))
                using (var server = new CameraStreamServer(identity.Certificate, identity.AccessKey, logger, IPAddress.Any, settings.Port))
                using (var recording = new MotionRecordingService(options => new SkiaMotionMeter(options), logger, server, () => new KinectProcess()))
                {
                    server.StatusProvider = recording.GetStatusJson;
                    server.ReloadRequested += (sender, e) => RequestReload();
                    server.ChangeCamera = ChangeCamera;
                    server.Start();
                    recording.Start(settings);

                    var endpoint = new RecorderEndpoint
                    {
                        MachineName = Environment.MachineName,
                        Address = GetPublicAddress(settings),
                        Port = server.Port,
                        CertificateHash = server.CertificateHash,
                        AccessKey = identity.AccessKey
                    };
                    logger.LogInformation($"The camera windows reach the recorder at {endpoint.BaseUrl}. LiveView on another computer needs the ConnectionUrl of {paths.RegistrationFile}.");

                    while (!stoppingToken.IsCancellationRequested)
                    {
                        Publish(endpoint);
                        if (!await reloadSignal.WaitAsync(HeartbeatInterval, stoppingToken).ConfigureAwait(false))
                        {
                            continue;
                        }

                        await Task.Delay(SettleTime, stoppingToken).ConfigureAwait(false);
                        DrainReloadSignal();
                        var changed = TryLoadSettings();
                        if (changed == null)
                        {
                            continue;
                        }

                        if (changed.Port != settings.Port)
                        {
                            logger.LogWarning($"The port was changed to {changed.Port}: it takes effect when the service is restarted, until then it stays {server.Port}.");
                        }

                        var newAddress = GetPublicAddress(changed);
                        if (newAddress != endpoint.Address)
                        {
                            endpoint.Address = newAddress;
                            logger.LogInformation($"The camera windows reach the recorder at {endpoint.BaseUrl}.");
                        }

                        settings = changed;
                        _ = recording.Apply(settings);
                    }
                }
            }
        }

        /// <summary>
        /// Waits for valid settings: a missing file is created with no cameras (to be filled in), an invalid one is read again when it changes.
        /// </summary>
        private async Task<RecorderSettings> LoadFirstSettingsAsync(CancellationToken stoppingToken)
        {
            if (!File.Exists(paths.SettingsFile))
            {
                try
                {
                    new RecorderSettings().Save(paths.SettingsFile);
                    SettingsFileAccess.Restrict(paths.SettingsFile);
                    logger.LogWarning($"There was no settings file, an empty one was created: {paths.SettingsFile}. Add the cameras to it, the recorder reads it again when it is saved.");
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
                {
                    logger.LogError($"The settings file {paths.SettingsFile} does not exist and cannot be created: {ex.Message}");
                }
            }

            while (true)
            {
                var settings = TryLoadSettings();
                if (settings != null)
                {
                    return settings;
                }

                // Read again when the file changes, or every 30 seconds.
                _ = await reloadSignal.WaitAsync(HeartbeatInterval, stoppingToken).ConfigureAwait(false);
                await Task.Delay(SettleTime, stoppingToken).ConfigureAwait(false);
                DrainReloadSignal();
            }
        }

        /// <summary>Null when the file cannot be read or is not valid; the error is logged once until it changes.</summary>
        internal RecorderSettings TryLoadSettings()
        {
            try
            {
                var settings = RecorderSettings.Load(paths.SettingsFile);
                if (lastSettingsError != null)
                {
                    logger.LogInformation($"The settings file is valid again: {paths.SettingsFile}.");
                }

                lastSettingsError = null;
                logger.LogInformation($"Settings: {settings}.");
                return settings;
            }
            // InvalidDataException is not an IOException: a file that is not valid (e.g. half saved) must not stop the service.
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                if (lastSettingsError != ex.Message)
                {
                    lastSettingsError = ex.Message;
                    logger.LogError($"The settings cannot be used, the recorder goes on with the previous ones (if it has any): {ex.Message}");
                }

                return null;
            }
        }

        /// <summary>LiveView turned something on or off at a camera, or added a camera. Returns null, or the reason why it cannot be done.</summary>
        internal string ChangeCamera(int id, RecorderCameraSettings settings)
        {
            lock (changeLock)
            {
                try
                {
                    var changed = RecorderSettingsEditor.SetCamera(File.ReadAllText(paths.SettingsFile), id, settings);
                    var recorderSettings = RecorderSettings.Parse(changed, paths.SettingsFile);
                    var camera = recorderSettings.Cameras.Find(item => item.Id == id);
                    if (camera.Record && String.IsNullOrWhiteSpace(recorderSettings.MotionRecording.GetCameraFolder(camera)))
                    {
                        return $"The recorder has no folder for the recordings: set the Folder of MotionRecording in {paths.SettingsFile} on {Environment.MachineName}.";
                    }

                    SettingsFileAccess.Replace(paths.SettingsFile, changed);
                    logger.LogInformation($"The settings of camera {camera.Description} were changed by LiveView: record: {camera.Record}, continuous: {camera.Continuous}, sound: {camera.Sound}.");
                    RequestReload();
                    return null;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
                {
                    logger.LogError($"The settings of camera {id} cannot be changed: {ex.Message}");
                    return ex.Message;
                }
            }
        }

        /// <summary>The registration file of this computer: LiveView finds the recorder through it.</summary>
        private void Publish(RecorderEndpoint endpoint)
        {
            endpoint.LastSeenUtc = DateTime.UtcNow;
            try
            {
                RecorderRegistrationFile.Write(endpoint, paths.RegistrationFile);
                lastRegistrationError = null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Logged once, not every 30 seconds.
                if (lastRegistrationError != ex.Message)
                {
                    lastRegistrationError = ex.Message;
                    logger.LogError($"The recorder cannot write its registration file {paths.RegistrationFile}: {ex.Message}");
                }
            }
        }

        private static string GetPublicAddress(RecorderSettings settings)
        {
            return String.IsNullOrWhiteSpace(settings.PublicAddress) ? Dns.GetHostName() : settings.PublicAddress.Trim();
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

        /// <summary>A change of the file asks for a reload. Null when the folder does not exist (then it is read every 30 seconds).</summary>
        private FileSystemWatcher Watch(string path)
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(path));
            try
            {
                Directory.CreateDirectory(folder);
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
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                logger.LogWarning($"The settings file cannot be watched ({ex.Message}), changes are noticed when the service is restarted.");
                return null;
            }
        }
    }
}
