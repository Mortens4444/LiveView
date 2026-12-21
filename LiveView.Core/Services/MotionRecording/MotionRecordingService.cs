using Database.Interfaces;
using Database.Models;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// The work of the LiveView.Recorder service:
    /// <list type="bullet">
    /// <item>records the motion of the cameras whose properties ask for it (<see cref="Camera.MotionRecording"/>), continuously;</item>
    /// <item>serves the stream of every HTTP(S) MJPEG camera to the camera windows through the <see cref="CameraStreamServer"/>:
    /// a recorded camera from its recording, another one from a connection opened while it has viewers (and <see cref="ViewerLinger"/> after the last);</item>
    /// <item>deletes the images older than the retention every hour.</item>
    /// </list>
    /// <see cref="Reload"/> reads the cameras and the settings again, and restarts the streams only when something relevant changed.
    /// </summary>
    public sealed class MotionRecordingService : IDisposable
    {
        public static readonly TimeSpan RetentionCheckInterval = TimeSpan.FromHours(1);

        /// <summary>A camera that is not recorded stays connected this long after its last viewer left (a window reopened at once finds it running).</summary>
        public static readonly TimeSpan ViewerLinger = TimeSpan.FromSeconds(30);

        /// <summary>A stream is "receiving" in the status when its last image is not older than this.</summary>
        private static readonly TimeSpan ReceivingWindow = TimeSpan.FromSeconds(15);

        private readonly ICameraRepository cameraRepository;
        private readonly Func<MotionRecordingOptions, IMotionMeter> motionMeterFactory;
        private readonly ILogger logger;
        private readonly Func<MotionRecordingOptions> optionsProvider;
        private readonly CameraStreamServer streamServer;
        private readonly CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
        private readonly object sync = new object();
        private readonly Dictionary<int, RunningStream> running = new Dictionary<int, RunningStream>();
        private Dictionary<int, Camera> streamableCameras = new Dictionary<int, Camera>();
        private MotionRecordingOptions options;
        private string fingerprint;
        private bool started;

        /// <param name="optionsProvider">Reads the settings; called at the start and at every <see cref="Reload"/>.</param>
        /// <param name="streamServer">Serves the streams to the camera windows; null: only recording.</param>
        public MotionRecordingService(ICameraRepository cameraRepository, Func<MotionRecordingOptions, IMotionMeter> motionMeterFactory, ILogger logger,
            Func<MotionRecordingOptions> optionsProvider, CameraStreamServer streamServer = null)
        {
            this.cameraRepository = cameraRepository ?? throw new ArgumentNullException(nameof(cameraRepository));
            this.motionMeterFactory = motionMeterFactory ?? throw new ArgumentNullException(nameof(motionMeterFactory));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.optionsProvider = optionsProvider ?? throw new ArgumentNullException(nameof(optionsProvider));
            this.streamServer = streamServer;
        }

        /// <summary>The streams read now: the recorded cameras and the ones with viewers.</summary>
        public IReadOnlyList<CameraStreamReader> Streams
        {
            get
            {
                lock (sync)
                {
                    return running.Values.Select(item => item.Reader).ToList();
                }
            }
        }

        public MotionRecordingOptions Options
        {
            get
            {
                lock (sync)
                {
                    return options;
                }
            }
        }

        public void Start()
        {
            lock (sync)
            {
                if (started)
                {
                    return;
                }

                started = true;
                options = optionsProvider();
                logger.LogInformation($"Motion recording: {options}.");
                var cameras = cameraRepository.SelectAll().ToList();
                fingerprint = GetFingerprint(cameras, options);
                Apply(cameras);
            }

            if (streamServer != null)
            {
                streamServer.ViewersChanged += StreamServer_ViewersChanged;
            }

            var cancellationToken = cancellationTokenSource.Token;
            _ = Task.Run(() => DeleteExpiredImagesAsync(cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Reads the cameras and the settings again. When something that matters to the recording or the streams changed, every stream
        /// is restarted (a motion in progress ends, the images saved so far are kept). Returns true when it restarted them.
        /// </summary>
        public bool Reload()
        {
            lock (sync)
            {
                if (!started || cancellationTokenSource.IsCancellationRequested)
                {
                    return false;
                }

                var newOptions = optionsProvider();
                var cameras = cameraRepository.SelectAll().ToList();
                var newFingerprint = GetFingerprint(cameras, newOptions);
                if (newFingerprint == fingerprint)
                {
                    return false;
                }

                StopAll();
                fingerprint = newFingerprint;
                if (newOptions.ToString() != options.ToString())
                {
                    logger.LogInformation($"Motion recording settings changed: {newOptions}.");
                }

                options = newOptions;
                Apply(cameras);
                logger.LogInformation("Motion recording: the cameras or the settings changed, the streams were restarted.");
                return true;
            }
        }

        /// <summary>The state of the cameras as JSON, for GET /status of the <see cref="CameraStreamServer"/>.</summary>
        public string GetStatusJson()
        {
            lock (sync)
            {
                var now = DateTime.UtcNow;
                var cameras = streamableCameras.Values.OrderBy(camera => camera.Id).Select(camera =>
                {
                    running.TryGetValue(camera.Id, out var item);
                    var reader = item?.Reader;
                    var recorder = reader?.Recorder;
                    return new RecorderCameraStatus
                    {
                        Id = camera.Id,
                        Name = camera.CameraName,
                        Recorded = recorder != null,
                        Connected = reader != null,
                        Receiving = reader?.LastImageTime != null && now - reader.LastImageTime.Value < ReceivingWindow,
                        LastImageUtc = reader?.LastImageTime,
                        Viewers = streamServer?.GetViewerCount(camera.Id) ?? 0,
                        Motion = recorder?.Motion ?? false,
                        SavedImages = recorder?.SavedImages ?? 0,
                        Folder = recorder?.CameraFolder
                    };
                }).ToList();

                return JsonSerializer.Serialize(new RecorderStatus
                {
                    MachineName = Environment.MachineName,
                    Options = options?.ToString(),
                    DefaultFolder = options?.Folder,
                    Cameras = cameras
                });
            }
        }

        /// <summary>Stops the recording; the tasks end at their next await.</summary>
        public void Dispose()
        {
            if (streamServer != null)
            {
                streamServer.ViewersChanged -= StreamServer_ViewersChanged;
            }

            lock (sync)
            {
                cancellationTokenSource.Cancel();
                StopAll();
            }
        }

        /// <summary>Called under the lock.</summary>
        private void Apply(List<Camera> cameras)
        {
            var streamable = cameras.Where(CameraStreamReader.IsMjpegStream).ToList();
            foreach (var camera in cameras.Where(camera => camera.MotionRecording && !CameraStreamReader.IsMjpegStream(camera)))
            {
                logger.LogWarning($"Motion recording of camera '{camera.CameraName}' (id: {camera.Id}) is skipped: its stream URL is not an HTTP(S) MJPEG stream.");
            }

            streamableCameras = streamable.ToDictionary(camera => camera.Id);
            streamServer?.SetCameras(streamableCameras.Keys);

            var recorded = 0;
            foreach (var camera in streamable.Where(camera => camera.MotionRecording))
            {
                if (String.IsNullOrWhiteSpace(options.GetFolder(camera)))
                {
                    logger.LogWarning($"Motion recording of camera '{camera.CameraName}' (id: {camera.Id}) is skipped: it has no folder, and there is no {MotionRecordingOptions.FolderKey} in the config.");
                    continue;
                }

                StartStream(camera, true);
                recorded++;
            }

            // A camera window may be connected already (e.g. after a reload): its camera is read for it again.
            foreach (var camera in streamable.Where(camera => !running.ContainsKey(camera.Id) && (streamServer?.GetViewerCount(camera.Id) ?? 0) > 0))
            {
                StartStream(camera, false);
            }

            if (recorded == 0)
            {
                logger.LogInformation("Motion recording: no camera is recorded (it can be turned on in the camera properties).");
            }
        }

        /// <summary>Called under the lock. <paramref name="record"/>: the camera is recorded too, not only shown.</summary>
        private void StartStream(Camera camera, bool record)
        {
            var streamCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationTokenSource.Token);
            var recorder = record ? new CameraMotionRecorder(camera, options, motionMeterFactory(options), logger) : null;
            var reader = new CameraStreamReader(camera, logger, streamServer, recorder);
            running[camera.Id] = new RunningStream(reader, streamCancellation);
            var cancellationToken = streamCancellation.Token;
            _ = Task.Run(() => reader.RunAsync(cancellationToken), cancellationToken);
        }

        /// <summary>Called under the lock.</summary>
        private void StopStream(int cameraId)
        {
            if (running.TryGetValue(cameraId, out var item))
            {
                running.Remove(cameraId);
                item.Stop();
            }
        }

        /// <summary>Called under the lock.</summary>
        private void StopAll()
        {
            foreach (var cameraId in running.Keys.ToList())
            {
                StopStream(cameraId);
            }
        }

        private void StreamServer_ViewersChanged(object sender, int cameraId)
        {
            lock (sync)
            {
                if (cancellationTokenSource.IsCancellationRequested || !streamableCameras.TryGetValue(cameraId, out var camera))
                {
                    return;
                }

                var viewers = streamServer.GetViewerCount(cameraId);
                running.TryGetValue(cameraId, out var item);
                if (viewers > 0)
                {
                    if (item == null)
                    {
                        StartStream(camera, false);
                    }
                    else
                    {
                        item.CancelPendingStop();
                    }
                }
                else if (item != null && item.Reader.Recorder == null)
                {
                    ScheduleStop(cameraId, item);
                }
            }
        }

        /// <summary>Called under the lock: stops the stream read only for viewers when it still has none after <see cref="ViewerLinger"/>.</summary>
        private void ScheduleStop(int cameraId, RunningStream item)
        {
            var stopToken = item.NewPendingStop();
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(ViewerLinger, stopToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                lock (sync)
                {
                    if (running.TryGetValue(cameraId, out var current) && ReferenceEquals(current, item) && streamServer.GetViewerCount(cameraId) == 0)
                    {
                        StopStream(cameraId);
                        streamServer.Reset(cameraId);
                    }
                }
            });
        }

        private async Task DeleteExpiredImagesAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var retentionDays = Options.RetentionDays;
                var folders = Streams.Where(reader => reader.Recorder != null).Select(reader => reader.Recorder.RootFolder).Distinct(StringComparer.OrdinalIgnoreCase);
                foreach (var folder in folders)
                {
                    try
                    {
                        var deleted = MotionRecordingRetention.DeleteExpired(folder, retentionDays, DateTime.Now);
                        if (deleted > 0)
                        {
                            logger.LogInformation($"Motion recording: {deleted} images older than {retentionDays} days deleted from {folder}.");
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        logger.LogWarning($"Motion recording: the expired images cannot be deleted from {folder}: {ex.Message}");
                    }
                }

                try
                {
                    await Task.Delay(RetentionCheckInterval, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>Everything of the cameras and the settings that the streams and the recording depend on.</summary>
        internal static string GetFingerprint(IEnumerable<Camera> cameras, MotionRecordingOptions options)
        {
            var builder = new StringBuilder(options?.ToString());
            foreach (var camera in cameras.OrderBy(camera => camera.Id))
            {
                builder.Append('\n').Append(camera.Id).Append('|').Append(camera.CameraName).Append('|').Append(camera.StreamUrl)
                    .Append('|').Append(camera.EncryptedUsername).Append('|').Append(camera.EncryptedPassword)
                    .Append('|').Append(camera.MotionRecording).Append('|').Append(camera.MotionRecordingFolder);
            }

            return builder.ToString();
        }

        private sealed class RunningStream
        {
            private readonly CancellationTokenSource cancellation;
            private CancellationTokenSource pendingStop;

            public RunningStream(CameraStreamReader reader, CancellationTokenSource cancellation)
            {
                Reader = reader;
                this.cancellation = cancellation;
            }

            public CameraStreamReader Reader { get; }

            public CancellationToken NewPendingStop()
            {
                CancelPendingStop();
                pendingStop = new CancellationTokenSource();
                return pendingStop.Token;
            }

            public void CancelPendingStop()
            {
                pendingStop?.Cancel();
                pendingStop?.Dispose();
                pendingStop = null;
            }

            public void Stop()
            {
                CancelPendingStop();
                cancellation.Cancel();
                cancellation.Dispose();
            }
        }
    }
}
