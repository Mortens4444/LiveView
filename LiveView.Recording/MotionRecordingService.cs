using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recording
{
    /// <summary>
    /// The work of the recorder service, for the cameras of its settings (<see cref="RecorderSettings"/>):
    /// <list type="bullet">
    /// <item>records the motion of the cameras with <see cref="RecorderCamera.Record"/>, continuously;</item>
    /// <item>serves the stream of every camera to the camera windows through the <see cref="CameraStreamServer"/>:
    /// a recorded camera from its recording, another one from a connection opened while it has viewers (and <see cref="ViewerLinger"/> after the last);</item>
    /// <item>deletes the images and videos older than the retention every hour.</item>
    /// </list>
    /// <see cref="Apply"/> takes changed settings: only the cameras that changed are restarted (all recorded ones when the common settings changed).
    /// </summary>
    public sealed class MotionRecordingService : IDisposable
    {
        public static readonly TimeSpan RetentionCheckInterval = TimeSpan.FromHours(1);

        /// <summary>A camera that is not recorded stays connected this long after its last viewer left (a window reopened at once finds it running).</summary>
        public static readonly TimeSpan ViewerLinger = TimeSpan.FromSeconds(30);

        /// <summary>At the stop of the service the streams get this long to finish their videos.</summary>
        private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(5);

        /// <summary>A stream is "receiving" in the status when its last image is not older than this.</summary>
        private static readonly TimeSpan ReceivingWindow = TimeSpan.FromSeconds(15);

        private readonly Func<MotionRecordingOptions, IMotionMeter> motionMeterFactory;
        private readonly ILogger logger;
        private readonly CameraStreamServer streamServer;
        private readonly Func<IKinectCamera> kinectFactory;
        private readonly CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
        private readonly object sync = new object();
        private readonly Dictionary<int, RunningStream> running = new Dictionary<int, RunningStream>();
        private Dictionary<int, RecorderCamera> cameras = new Dictionary<int, RecorderCamera>();
        private MotionRecordingOptions options = new MotionRecordingOptions();
        private bool started;

        /// <param name="streamServer">Serves the streams to the camera windows; null: only recording.</param>
        /// <param name="kinectFactory">For the camera with the URL <see cref="KinectCamera.Url"/>; null: it cannot be read.</param>
        public MotionRecordingService(Func<MotionRecordingOptions, IMotionMeter> motionMeterFactory, ILogger logger, CameraStreamServer streamServer = null, Func<IKinectCamera> kinectFactory = null)
        {
            this.motionMeterFactory = motionMeterFactory ?? throw new ArgumentNullException(nameof(motionMeterFactory));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.streamServer = streamServer;
            this.kinectFactory = kinectFactory;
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

        public void Start(RecorderSettings settings)
        {
            lock (sync)
            {
                if (started)
                {
                    return;
                }

                started = true;
            }

            Apply(settings);
            if (streamServer != null)
            {
                streamServer.ViewersChanged += StreamServer_ViewersChanged;
            }

            var cancellationToken = cancellationTokenSource.Token;
            _ = Task.Run(() => DeleteExpiredImagesAsync(cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Takes the (changed) settings. A camera that was removed or changed is stopped (a motion in progress ends, the images saved so far are kept),
        /// a new or changed one is started. When the common motion recording settings changed, every recorded camera is restarted.
        /// Returns the number of cameras stopped or started.
        /// </summary>
        public int Apply(RecorderSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            lock (sync)
            {
                if (cancellationTokenSource.IsCancellationRequested)
                {
                    return 0;
                }

                var newOptions = settings.MotionRecording ?? new MotionRecordingOptions();
                var optionsChanged = newOptions.ToString() != options.ToString();
                if (optionsChanged)
                {
                    logger.LogInformation($"Motion recording: {newOptions}.");
                }

                options = newOptions;
                foreach (var camera in settings.Cameras.Where(camera => !CameraStreamReader.CanRead(camera.Url)))
                {
                    logger.LogWarning($"Camera {camera.Description} is skipped: its URL is not an HTTP(S) MJPEG or an RTSP stream."); // The URL may contain a password.
                }

                var newCameras = settings.Cameras.Where(camera => CameraStreamReader.CanRead(camera.Url)).ToDictionary(camera => camera.Id);
                var changes = 0;
                foreach (var item in running.ToList())
                {
                    var keep = newCameras.TryGetValue(item.Key, out var camera)
                        && camera.Fingerprint == item.Value.Reader.Camera.Fingerprint
                        && !(optionsChanged && item.Value.Reader.Recorder != null)
                        // Shown only for its viewers until now, because there was no folder for its recordings.
                        && !(item.Value.Reader.Recorder == null && camera.Record && HasFolder(camera));
                    if (!keep)
                    {
                        StopStream(item.Key);
                        changes++;
                    }
                }

                cameras = newCameras;
                streamServer?.SetCameras(cameras.Keys);

                foreach (var camera in cameras.Values.Where(camera => !running.ContainsKey(camera.Id)))
                {
                    var record = camera.Record;
                    if (record && !HasFolder(camera))
                    {
                        logger.LogWarning($"Motion recording of camera {camera.Description} is skipped: it has no Folder, and MotionRecording.Folder is not set either.");
                        record = false;
                    }

                    // A camera window may be connected already (e.g. after a change): its camera is read for it again.
                    if (record || (streamServer?.GetViewerCount(camera.Id) ?? 0) > 0)
                    {
                        StartStream(camera, record);
                        changes++;
                    }
                }

                var recorded = running.Values.Count(item => item.Reader.Recorder != null);
                if (changes > 0)
                {
                    logger.LogInformation(recorded == 0
                        ? $"Motion recording: no camera is recorded ({cameras.Count} cameras are served to the camera windows)."
                        : $"Motion recording: {recorded} of {cameras.Count} cameras are recorded.");
                }

                return changes;
            }
        }

        private bool HasFolder(RecorderCamera camera)
        {
            return !String.IsNullOrWhiteSpace(options.GetCameraFolder(camera));
        }

        /// <summary>The state of the cameras as JSON, for GET /status of the <see cref="CameraStreamServer"/>.</summary>
        public string GetStatusJson()
        {
            lock (sync)
            {
                var now = DateTime.UtcNow;
                var list = cameras.Values.OrderBy(camera => camera.Id).Select(camera =>
                {
                    running.TryGetValue(camera.Id, out var item);
                    var reader = item?.Reader;
                    var recorder = reader?.Recorder;
                    return new RecorderCameraStatus
                    {
                        Id = camera.Id,
                        Name = camera.DisplayName,
                        Settings = new RecorderCameraSwitches { Record = camera.Record, Continuous = camera.Continuous, Sound = camera.Sound },
                        Recorded = recorder != null,
                        Continuous = recorder != null && camera.Continuous,
                        ReceivingSound = item?.SoundReader?.LastSoundTime != null && now - item.SoundReader.LastSoundTime.Value < ReceivingWindow,
                        Connected = reader != null,
                        Receiving = reader?.LastImageTime != null && now - reader.LastImageTime.Value < ReceivingWindow,
                        LastImageUtc = reader?.LastImageTime,
                        Viewers = streamServer?.GetViewerCount(camera.Id) ?? 0,
                        Motion = recorder?.Motion ?? false,
                        MotionCount = recorder?.MotionCount ?? 0,
                        SavedImages = recorder?.SavedImages ?? 0,
                        SavedVideos = recorder?.SavedVideos ?? 0,
                        Folder = recorder?.CameraFolder ?? (camera.Record ? options.GetCameraFolder(camera) : null)
                    };
                }).ToList();

                return JsonSerializer.Serialize(new RecorderStatus
                {
                    MachineName = Environment.MachineName,
                    Options = options.ToString(),
                    DefaultFolder = options.Folder,
                    CanChangeCameras = streamServer?.ChangeCamera != null,
                    CanReplay = streamServer != null,
                    Cameras = list
                });
            }
        }

        /// <summary>Stops the recording, and waits a little for the streams to finish their videos.</summary>
        public void Dispose()
        {
            if (streamServer != null)
            {
                streamServer.ViewersChanged -= StreamServer_ViewersChanged;
            }

            List<Task> tasks;
            lock (sync)
            {
                cancellationTokenSource.Cancel();
                tasks = running.Values.Select(item => item.Task).ToList();
                foreach (var cameraId in running.Keys.ToList())
                {
                    StopStream(cameraId);
                }
            }

            try
            {
                _ = Task.WaitAll(tasks.ToArray(), StopTimeout);
            }
            catch (AggregateException)
            {
                // A stream that failed has nothing to finish.
            }
        }

        /// <summary>Called under the lock. <paramref name="record"/>: the camera is recorded too, not only shown.</summary>
        private void StartStream(RecorderCamera camera, bool record)
        {
            var streamCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationTokenSource.Token);
            CameraMotionRecorder recorder = null;
            if (record)
            {
                var cameraOptions = options.ForCamera(camera);
                if (camera.HasOwnMotionThresholds)
                {
                    logger.LogInformation($"Motion recording of camera {camera.Description}: own thresholds, motion above " +
                        $"{cameraOptions.MinimumChangedPercent.ToString(CultureInfo.InvariantCulture)}% changed, noise threshold: {cameraOptions.NoiseThreshold}.");
                }

                recorder = new CameraMotionRecorder(camera, cameraOptions, motionMeterFactory(cameraOptions), logger);
                if (camera.HasTracking)
                {
                    logger.LogInformation($"Camera {camera.Description} follows the motion with its presets: {camera.Tracking}.");
                    recorder.Tracker = new PresetTracker(camera, camera.Tracking, CameraCommandSender.SendAsync, logger);
                }
            }
            else if (camera.HasTracking)
            {
                logger.LogWarning($"Camera {camera.Description} has Tracking, but it is not recorded (Record is false): it does not move.");
            }

            var hasSound = CameraStreamReader.IsMjpegStream(camera.Url);
            if (recorder != null && camera.Sound && !hasSound)
            {
                logger.LogWarning($"The sound of camera {camera.Description} is not recorded: the recorder cannot read the sound of an RTSP stream or of a Kinect.");
            }

            var soundReader = recorder != null && camera.Sound && hasSound ? CameraSoundReader.Create(camera, recorder.AddSound, logger) : null;
            var reader = new CameraStreamReader(camera, logger, streamServer, recorder, kinectFactory);
            var cancellationToken = streamCancellation.Token;
            var task = Task.Run(async () =>
            {
                var soundTask = soundReader?.RunAsync(cancellationToken) ?? Task.CompletedTask;
                try
                {
                    await reader.RunAsync(cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    recorder?.Dispose();
                }
                await soundTask.ConfigureAwait(false);
            });
            running[camera.Id] = new RunningStream(reader, soundReader, streamCancellation, task);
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

        private void StreamServer_ViewersChanged(object sender, int cameraId)
        {
            lock (sync)
            {
                if (cancellationTokenSource.IsCancellationRequested || !cameras.TryGetValue(cameraId, out var camera))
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

        /// <summary>
        /// The folders the retention cleans: also those of the cameras that are not recorded any more, or their last recordings would remain for ever.
        /// The folder of a camera that was deleted or renamed is not known here, it is left alone.
        /// </summary>
        private List<string> RecordingFolders
        {
            get
            {
                lock (sync)
                {
                    return cameras.Values.Select(camera => Options.GetCameraFolder(camera))
                        .Where(folder => !String.IsNullOrWhiteSpace(folder))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }
            }
        }

        private async Task DeleteExpiredImagesAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var retentionDays = Options.RetentionDays;
                foreach (var folder in RecordingFolders)
                {
                    try
                    {
                        var errors = new List<Exception>();
                        var deleted = MotionRecordingRetention.DeleteExpired(folder, retentionDays, DateTime.Now, errors.Add);
                        if (deleted > 0)
                        {
                            logger.LogInformation($"Motion recording: {deleted} images and videos older than {retentionDays} days deleted from {folder}.");
                        }
                        if (errors.Count > 0)
                        {
                            logger.LogWarning($"Motion recording: {errors.Count} expired images, videos or folders cannot be deleted from {folder}, the first one: {errors[0].Message}");
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        logger.LogWarning($"Motion recording: the expired images and videos cannot be deleted from {folder}: {ex.Message}");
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

        private sealed class RunningStream
        {
            private readonly CancellationTokenSource cancellation;
            private CancellationTokenSource pendingStop;

            public RunningStream(CameraStreamReader reader, CameraSoundReader soundReader, CancellationTokenSource cancellation, Task task)
            {
                Reader = reader;
                SoundReader = soundReader;
                this.cancellation = cancellation;
                Task = task;
            }

            public CameraStreamReader Reader { get; }

            /// <summary>Null when the sound of the camera is not recorded.</summary>
            public CameraSoundReader SoundReader { get; }

            /// <summary>Reads the stream; ends after <see cref="Stop"/> (the video of the recorder is finished by then).</summary>
            public Task Task { get; }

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
