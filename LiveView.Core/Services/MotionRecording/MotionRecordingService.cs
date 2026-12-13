using Database.Interfaces;
using Database.Models;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Runs the motion recording of the cameras whose properties ask for it (<see cref="Camera.MotionRecording"/>) in the background,
    /// and deletes the images older than the retention every hour. The common settings come from the config, see <see cref="MotionRecordingOptions"/>.
    /// The camera windows get the streams of the recorded cameras from the recording, see <see cref="MjpegRelay"/>.
    /// </summary>
    public sealed class MotionRecordingService : IDisposable
    {
        public static readonly TimeSpan RetentionCheckInterval = TimeSpan.FromHours(1);

        private readonly ICameraRepository cameraRepository;
        private readonly Func<MotionRecordingOptions, IMotionMeter> motionMeterFactory;
        private readonly ILogger logger;
        private readonly MotionRecordingOptions options;
        private readonly CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
        private readonly object sync = new object();
        private CancellationTokenSource recordersCancellationTokenSource;
        private List<CameraMotionRecorder> recorders = new List<CameraMotionRecorder>();
        private MjpegRelay relay;
        private bool started;

        public MotionRecordingService(ICameraRepository cameraRepository, Func<MotionRecordingOptions, IMotionMeter> motionMeterFactory, ILogger logger, MotionRecordingOptions options)
        {
            this.cameraRepository = cameraRepository ?? throw new ArgumentNullException(nameof(cameraRepository));
            this.motionMeterFactory = motionMeterFactory ?? throw new ArgumentNullException(nameof(motionMeterFactory));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
        }

        /// <summary>The cameras recorded now.</summary>
        public IReadOnlyList<CameraMotionRecorder> Recorders
        {
            get
            {
                lock (sync)
                {
                    return recorders.ToList();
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
                logger.LogInformation($"Motion recording: {options}.");
                StartRelay();
                StartRecorders();
            }

            var cancellationToken = cancellationTokenSource.Token;
            _ = Task.Run(() => DeleteExpiredImagesAsync(cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Reads the cameras again and restarts their recording, e.g. after the motion recording settings of a camera were changed.
        /// A motion in progress ends (the images saved so far are kept).
        /// </summary>
        public void Reload()
        {
            lock (sync)
            {
                if (!started || cancellationTokenSource.IsCancellationRequested)
                {
                    return;
                }

                StopRecorders();
                StartRecorders();
            }
        }

        /// <summary>Stops the recording; the tasks end at their next await.</summary>
        public void Dispose()
        {
            lock (sync)
            {
                cancellationTokenSource.Cancel();
                StopRecorders();
                relay?.Dispose();
                relay = null;
            }
        }

        private void StartRecorders()
        {
            var cameras = cameraRepository.SelectAll().Where(camera => camera.MotionRecording).ToList();
            var recordable = new List<Camera>();
            foreach (var camera in cameras)
            {
                if (String.IsNullOrWhiteSpace(options.GetFolder(camera)))
                {
                    logger.LogWarning($"Motion recording of camera '{camera.CameraName}' (id: {camera.Id}) is skipped: it has no folder, and there is no {MotionRecordingOptions.FolderKey} in the config.");
                    continue;
                }

                recordable.Add(camera);
            }

            relay?.SetCameras(recordable.Where(CameraMotionRecorder.IsMjpegStream).Select(camera => camera.Id));
            recordersCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationTokenSource.Token);
            var cancellationToken = recordersCancellationTokenSource.Token;
            recorders = recordable.Select(camera => new CameraMotionRecorder(camera, options, motionMeterFactory(options), logger, relay: relay)).ToList();
            foreach (var recorder in recorders)
            {
                _ = Task.Run(() => recorder.RunAsync(cancellationToken), cancellationToken);
            }

            if (recorders.Count == 0)
            {
                logger.LogInformation("Motion recording: no camera is recorded (it can be turned on in the camera properties).");
            }
        }

        private void StopRecorders()
        {
            recordersCancellationTokenSource?.Cancel();
            recordersCancellationTokenSource?.Dispose();
            recordersCancellationTokenSource = null;
            recorders = new List<CameraMotionRecorder>();
        }

        /// <summary>
        /// The camera windows started from now on get the recorded streams from this process instead of opening a second connection
        /// to the camera, see <see cref="MjpegRelay"/>. Without the relay (e.g. no free port) they connect to the camera as before.
        /// </summary>
        private void StartRelay()
        {
            try
            {
                relay = new MjpegRelay(Array.Empty<int>(), logger);
                relay.Start();
            }
            catch (SocketException ex)
            {
                logger.LogWarning($"Motion recording: the camera windows cannot share the recorded streams, they connect to the cameras themselves: {ex.Message}");
                relay?.Dispose();
                relay = null;
            }
        }

        private async Task DeleteExpiredImagesAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var folders = Recorders.Select(recorder => recorder.RootFolder).Distinct(StringComparer.OrdinalIgnoreCase);
                foreach (var folder in folders)
                {
                    try
                    {
                        var deleted = MotionRecordingRetention.DeleteExpired(folder, options.RetentionDays, DateTime.Now);
                        if (deleted > 0)
                        {
                            logger.LogInformation($"Motion recording: {deleted} images older than {options.RetentionDays} days deleted from {folder}.");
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
    }
}
