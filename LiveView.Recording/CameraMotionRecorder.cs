using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace LiveView.Recording
{
    /// <summary>
    /// Records the motion of one camera from the images its <see cref="CameraStreamReader"/> passes to it:
    /// <see cref="MotionRecordingOptions.ImagesPerSecond"/> images per second are compared to the previous one. While there is motion
    /// <list type="bullet">
    /// <item>the compared images are saved as JPEG files, together with the images before the motion and after its end
    /// (<see cref="MotionRecordingOptions.SaveImages"/>);</item>
    /// <item>every image of the stream goes into a video, from a few seconds before the motion to a few seconds after it
    /// (<see cref="MotionRecordingOptions.SaveVideo"/>, see <see cref="MjpegAviWriter"/>).</item>
    /// </list>
    /// The images are saved as the camera sent them (no re-encoding).
    /// Only the cameras of the settings with <see cref="RecorderCamera.Record"/> have one; the other cameras are only shown.
    /// Not thread safe: the reader of the camera calls it from one task.
    /// </summary>
    public sealed class CameraMotionRecorder : IDisposable
    {
        public static readonly TimeSpan DefaultWarmUp = TimeSpan.FromSeconds(3);

        /// <summary>
        /// A change of at least this part of <see cref="MotionRecordingOptions.MinimumChangedPercent"/> that is not motion is logged: it shows how far a missed motion
        /// (e.g. a person who was not recorded) was from the threshold. The biggest such change is logged at most once per <see cref="NearMissLogInterval"/>.
        /// </summary>
        public const double NearMissFraction = 0.5;

        public static readonly TimeSpan NearMissLogInterval = TimeSpan.FromMinutes(1);

        /// <summary>A video is continued in a new file above this size (AVI 1.0 files must stay below 2 GB).</summary>
        public const long MaxVideoBytes = 1L << 30;

        /// <summary>At most this many images are kept for the start of a video (a camera with a very high frame rate).</summary>
        private const int MaxVideoFramesBeforeMotion = 1000;

        private readonly RecorderCamera camera;
        private readonly MotionRecordingOptions options;
        private readonly IMotionMeter motionMeter;
        private readonly ILogger logger;
        private readonly Func<DateTime> clock;
        private readonly TimeSpan sampleInterval;
        private readonly Queue<KeyValuePair<DateTime, byte[]>> imagesBeforeMotion = new Queue<KeyValuePair<DateTime, byte[]>>();
        private readonly Queue<KeyValuePair<DateTime, byte[]>> videoFramesBeforeMotion = new Queue<KeyValuePair<DateTime, byte[]>>();

        private DateTime lastSampleTime = DateTime.MinValue;
        private DateTime? warmUpEnd;
        private bool motion;
        private int motionCount;
        private int imagesAfterMotionLeft;
        private int savedImages;
        private int totalSavedImages;
        private int totalSavedVideos;
        private MjpegAviWriter video;
        private string lastSaveError;
        private DateTime lastNearMissLog = DateTime.MinValue;
        private double nearMissPeak;
        private DateTime nearMissPeakTime;

        public CameraMotionRecorder(RecorderCamera camera, MotionRecordingOptions options, IMotionMeter motionMeter, ILogger logger, Func<DateTime> clock = null)
        {
            this.camera = camera ?? throw new ArgumentNullException(nameof(camera));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.motionMeter = motionMeter ?? throw new ArgumentNullException(nameof(motionMeter));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.clock = clock ?? (() => DateTime.Now);
            sampleInterval = TimeSpan.FromSeconds(1 / options.ImagesPerSecond);
            CameraFolder = options.GetCameraFolder(camera);
        }

        /// <summary>The images of this camera are saved under this folder, in yyyy-MM-dd day folders (the retention cleans them), see <see cref="MotionRecordingOptions.GetCameraFolder"/>.</summary>
        public string CameraFolder { get; }

        /// <summary>After the start of a stream (and after every reconnect) its images are not motion for this long, see <see cref="ProcessFrame"/>.</summary>
        public TimeSpan WarmUp { get; set; } = DefaultWarmUp;

        /// <summary>Follows a person with the presets of the camera (<see cref="RecorderCamera.Tracking"/>); null: the camera does not move.</summary>
        public PresetTracker Tracker { get; set; }

        /// <summary>True while a motion is being saved.</summary>
        public bool Motion => motion;

        /// <summary>Motions since the start, the one in progress included.</summary>
        public int MotionCount => motionCount;

        /// <summary>Images saved since the start.</summary>
        public int SavedImages => totalSavedImages;

        /// <summary>Videos finished since the start.</summary>
        public int SavedVideos => totalSavedVideos;

        private string CameraDescription => camera.Description;

        /// <summary>
        /// Processes one image of the stream. Called for every image: all of them can go into the video, only <see cref="MotionRecordingOptions.ImagesPerSecond"/>
        /// are compared (and saved as images).
        /// </summary>
        public void ProcessFrame(byte[] jpeg)
        {
            var now = clock();
            if (options.SaveVideo)
            {
                if (video != null)
                {
                    WriteVideoFrame(new KeyValuePair<DateTime, byte[]>(now, jpeg));
                }
                else
                {
                    RememberVideoFrameBeforeMotion(new KeyValuePair<DateTime, byte[]>(now, jpeg));
                }
            }

            if (now - lastSampleTime < sampleInterval)
            {
                return;
            }
            lastSampleTime = now;

            // The first images of a connection only set the reference: many cameras adjust their exposure and colors when a stream starts.
            if (!warmUpEnd.HasValue)
            {
                warmUpEnd = now + WarmUp;
            }

            var changedPercent = motionMeter.Measure(jpeg);
            if (!changedPercent.HasValue)
            {
                return;
            }

            var isMotion = changedPercent.Value > options.MinimumChangedPercent && now >= warmUpEnd.Value;
            if (Tracker != null && Tracker.Process(now, isMotion, motionMeter.LastRegion))
            {
                // The camera moves to a preset: its turning picture is not motion, and the picture after the move is not compared with the one before it.
                motionMeter.Reset();
                warmUpEnd = now + WarmUp;
                isMotion = false;
            }

            if (isMotion)
            {
                if (!motion)
                {
                    StartMotion(changedPercent.Value);
                }

                imagesAfterMotionLeft = options.ImagesAfterMotion;
                SaveImage(new KeyValuePair<DateTime, byte[]>(now, jpeg));
            }
            else if (motion && imagesAfterMotionLeft > 0)
            {
                SaveImage(new KeyValuePair<DateTime, byte[]>(now, jpeg));
                imagesAfterMotionLeft--;
                if (imagesAfterMotionLeft == 0)
                {
                    EndMotion();
                }
            }
            else
            {
                if (motion)
                {
                    EndMotion();
                }
                else if (now >= warmUpEnd.Value)
                {
                    NoteNearMiss(changedPercent.Value, now);
                }
                RememberImageBeforeMotion(new KeyValuePair<DateTime, byte[]>(now, jpeg));
            }
        }

        /// <summary>Logs the biggest change below the motion threshold, see <see cref="NearMissFraction"/>.</summary>
        private void NoteNearMiss(double changedPercent, DateTime now)
        {
            if (changedPercent > 0 && changedPercent >= options.MinimumChangedPercent * NearMissFraction && changedPercent > nearMissPeak)
            {
                nearMissPeak = changedPercent;
                nearMissPeakTime = now;
            }

            if (nearMissPeak > 0 && now - lastNearMissLog >= NearMissLogInterval)
            {
                logger.LogInformation($"Change of {nearMissPeak.ToString("0.00", CultureInfo.InvariantCulture)}% on camera {CameraDescription} at {nearMissPeakTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}, " +
                    $"not motion: its threshold is {options.MinimumChangedPercent.ToString(CultureInfo.InvariantCulture)}% changed (MinimumChangedPercent).");
                lastNearMissLog = now;
                nearMissPeak = 0;
            }
        }

        /// <summary>The stream was lost: a motion in progress ends, and the next image is not compared to an image from before the outage.</summary>
        public void StreamLost()
        {
            if (motion)
            {
                EndMotion();
            }
            imagesBeforeMotion.Clear();
            videoFramesBeforeMotion.Clear();
            motionMeter.Reset();
            lastSampleTime = DateTime.MinValue;
            warmUpEnd = null;
        }

        /// <summary>A video in progress is finished (the recording stops).</summary>
        public void Dispose()
        {
            CloseVideo();
        }

        private void StartMotion(double changedPercent)
        {
            motion = true;
            motionCount++;
            savedImages = 0;
            logger.LogInformation($"Motion on camera {CameraDescription} ({changedPercent.ToString("0.0", CultureInfo.InvariantCulture)}% changed), it is saved to {CameraFolder}.");
            while (imagesBeforeMotion.Count > 0)
            {
                SaveImage(imagesBeforeMotion.Dequeue());
            }

            if (options.SaveVideo)
            {
                // The video starts with the images before the motion; the current image is the last of them.
                while (videoFramesBeforeMotion.Count > 0)
                {
                    WriteVideoFrame(videoFramesBeforeMotion.Dequeue());
                }
            }
        }

        private void EndMotion()
        {
            motion = false;
            imagesAfterMotionLeft = 0;
            var videoInfo = video != null ? $", video: {video.Path} ({video.Frames} images, {video.Duration.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s)" : String.Empty;
            CloseVideo();
            logger.LogInformation($"Motion on camera {CameraDescription} ended, {savedImages} images saved{videoInfo}.");
        }

        private void RememberImageBeforeMotion(KeyValuePair<DateTime, byte[]> image)
        {
            if (options.ImagesBeforeMotion <= 0 || !options.SaveImages)
            {
                return;
            }

            imagesBeforeMotion.Enqueue(image);
            while (imagesBeforeMotion.Count > options.ImagesBeforeMotion)
            {
                imagesBeforeMotion.Dequeue();
            }
        }

        private void RememberVideoFrameBeforeMotion(KeyValuePair<DateTime, byte[]> frame)
        {
            videoFramesBeforeMotion.Enqueue(frame);
            var first = frame.Key - options.VideoBeforeMotion;
            while (videoFramesBeforeMotion.Count > MaxVideoFramesBeforeMotion || (videoFramesBeforeMotion.Count > 1 && videoFramesBeforeMotion.Peek().Key < first))
            {
                videoFramesBeforeMotion.Dequeue();
            }
        }

        private void SaveImage(KeyValuePair<DateTime, byte[]> image)
        {
            if (!options.SaveImages)
            {
                return;
            }

            var path = Path.Combine(GetDayFolder(image.Key), image.Key.ToString("HH-mm-ss.fff", CultureInfo.InvariantCulture) + ".jpg");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, image.Value);
                savedImages++;
                totalSavedImages++;
                lastSaveError = null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ReportSaveError(path, ex);
            }
        }

        /// <summary>Opens the video at its first image, and continues it in a new file when it became too long.</summary>
        private void WriteVideoFrame(KeyValuePair<DateTime, byte[]> frame)
        {
            if (video != null && (video.Duration >= TimeSpan.FromMinutes(options.MaxVideoMinutes) || video.Length >= MaxVideoBytes))
            {
                CloseVideo();
            }

            string path = null;
            try
            {
                if (video == null)
                {
                    path = Path.Combine(GetDayFolder(frame.Key), frame.Key.ToString("HH-mm-ss.fff", CultureInfo.InvariantCulture) + ".avi");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    video = new MjpegAviWriter(path);
                }

                path = video.Path;
                video.WriteFrame(frame.Value, frame.Key);
                lastSaveError = null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ReportSaveError(path, ex);
                CloseVideo();
            }
        }

        private void CloseVideo()
        {
            if (video == null)
            {
                return;
            }

            var finished = video;
            video = null;
            try
            {
                var frames = finished.Frames;
                finished.Dispose();
                if (frames > 0)
                {
                    totalSavedVideos++;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ReportSaveError(finished.Path, ex);
            }
        }

        private string GetDayFolder(DateTime time)
        {
            return Path.Combine(CameraFolder, time.ToString(MotionRecordingRetention.DayFolderFormat, CultureInfo.InvariantCulture));
        }

        /// <summary>A full or missing disk is logged once, not for every image.</summary>
        private void ReportSaveError(string path, Exception exception)
        {
            if (lastSaveError != exception.Message)
            {
                lastSaveError = exception.Message;
                logger.LogError($"Motion recording of camera {CameraDescription} cannot save {path}: {exception.Message}");
            }
        }
    }
}
