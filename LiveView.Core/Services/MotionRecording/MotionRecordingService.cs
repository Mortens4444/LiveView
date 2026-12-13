using Database.Interfaces;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Runs the motion recording of the cameras listed in the config (see <see cref="MotionRecordingOptions"/>) in the background,
    /// and deletes the images older than the retention every hour.
    /// </summary>
    public sealed class MotionRecordingService : IDisposable
    {
        public static readonly TimeSpan RetentionCheckInterval = TimeSpan.FromHours(1);

        private readonly ICameraRepository cameraRepository;
        private readonly Func<MotionRecordingOptions, IMotionMeter> motionMeterFactory;
        private readonly ILogger logger;
        private readonly MotionRecordingOptions options;
        private readonly CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
        private readonly List<Task> tasks = new List<Task>();

        public MotionRecordingService(ICameraRepository cameraRepository, Func<MotionRecordingOptions, IMotionMeter> motionMeterFactory, ILogger logger, MotionRecordingOptions options)
        {
            this.cameraRepository = cameraRepository ?? throw new ArgumentNullException(nameof(cameraRepository));
            this.motionMeterFactory = motionMeterFactory ?? throw new ArgumentNullException(nameof(motionMeterFactory));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
        }

        public void Start()
        {
            if (!options.IsEnabled)
            {
                logger.LogInformation($"Motion recording is off: no camera in {MotionRecordingOptions.CameraIdsKey} (or no {MotionRecordingOptions.FolderKey}).");
                return;
            }

            logger.LogInformation($"Motion recording: {options}.");
            var cancellationToken = cancellationTokenSource.Token;
            foreach (var cameraId in options.CameraIds)
            {
                var camera = cameraRepository.Select(cameraId);
                if (camera == null)
                {
                    logger.LogWarning($"Motion recording: there is no camera with id {cameraId} ({MotionRecordingOptions.CameraIdsKey}).");
                    continue;
                }

                var recorder = new CameraMotionRecorder(camera, options, motionMeterFactory(options), logger);
                tasks.Add(Task.Run(() => recorder.RunAsync(cancellationToken), cancellationToken));
            }
            tasks.Add(Task.Run(() => DeleteExpiredImagesAsync(cancellationToken), cancellationToken));
        }

        /// <summary>Stops the recording; the tasks end at their next await.</summary>
        public void Dispose()
        {
            cancellationTokenSource.Cancel();
        }

        private async Task DeleteExpiredImagesAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var deleted = MotionRecordingRetention.DeleteExpired(options.Folder, options.RetentionDays, DateTime.Now);
                    if (deleted > 0)
                    {
                        logger.LogInformation($"Motion recording: {deleted} images older than {options.RetentionDays} days deleted from {options.Folder}.");
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    logger.LogWarning($"Motion recording: the expired images cannot be deleted from {options.Folder}: {ex.Message}");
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
