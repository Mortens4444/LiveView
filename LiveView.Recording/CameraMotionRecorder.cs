using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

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
    /// With <see cref="RecorderCamera.Continuous"/> every image of the stream goes into the videos, whether there is motion or not.
    /// With <see cref="RecorderCamera.Sound"/> the videos have the sound of the camera too, see <see cref="AddSound"/>.
    /// The images are saved as the camera sent them (no re-encoding).
    /// Only the cameras of the settings with <see cref="RecorderCamera.Record"/> have one; the other cameras are only shown.
    /// Not thread safe: the reader of the camera calls it from one task. Only <see cref="AddSound"/> may be called from another one.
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

        /// <summary>A clock set back by less than this (a small correction) does not matter, see <see cref="ClockSetBack"/>.</summary>
        private static readonly TimeSpan MaxClockCorrection = TimeSpan.FromSeconds(1);

        /// <summary>A stream without an image for so long is reopened (<see cref="CameraStreamReader.StallTimeout"/>): a longer time between two images means that the clock was set forward.</summary>
        private static readonly TimeSpan MaxTimeBetweenImages = CameraStreamReader.StallTimeout + TimeSpan.FromSeconds(5);

        /// <summary>When the video of a motion cannot be written (a full disk, a network folder that is away), a new one is started after this long.</summary>
        private static readonly TimeSpan VideoRetryInterval = TimeSpan.FromSeconds(2);

        /// <summary>The images of a motion are kept for this long while its video cannot be written.</summary>
        private static readonly TimeSpan VideoRetryBuffer = TimeSpan.FromSeconds(5);

        /// <summary>A video that could not be finished is tried again at this interval, at most <see cref="MaxFinishAttempts"/> times (an hour).</summary>
        private static readonly TimeSpan FinishRetryInterval = TimeSpan.FromSeconds(10);

        private const int MaxFinishAttempts = 360;

        /// <summary>The continuous recording waits while the disk has less free space than this, so it leaves some for the motion recordings and for the computer.</summary>
        public const long MinFreeBytesForContinuous = 2L << 30;

        /// <summary>At most this many images are kept for the start of a video (a camera with a very high frame rate).</summary>
        private const int MaxVideoFramesBeforeMotion = 1000;

        /// <summary>At most this many pieces of the sound wait for an image (a minute of a Netwave camera).</summary>
        private const int MaxWaitingSounds = 1500;

        private readonly RecorderCamera camera;
        private readonly MotionRecordingOptions options;
        private readonly IMotionMeter motionMeter;
        private readonly ILogger logger;
        private readonly Func<DateTime> clock;
        private readonly TimeSpan sampleInterval;
        private readonly Queue<KeyValuePair<DateTime, byte[]>> imagesBeforeMotion = new Queue<KeyValuePair<DateTime, byte[]>>();
        private readonly Queue<KeyValuePair<DateTime, byte[]>> videoFramesBeforeMotion = new Queue<KeyValuePair<DateTime, byte[]>>();

        /// <summary>The sound waiting for the next image: only the task of the images writes the video.</summary>
        private readonly ConcurrentQueue<KeyValuePair<DateTime, byte[]>> sounds = new ConcurrentQueue<KeyValuePair<DateTime, byte[]>>();

        /// <summary>The videos that could not be finished, with the number of the attempts.</summary>
        private readonly Dictionary<MjpegAviWriter, int> unfinishedVideos = new Dictionary<MjpegAviWriter, int>();

        private DateTime lastFrameTime = DateTime.MinValue;
        private DateTime lastSampleTime = DateTime.MinValue;
        private DateTime? warmUpEnd;
        private bool motion;
        private int motionCount;
        private int imagesAfterMotionLeft;
        private int savedImages;
        private int totalSavedImages;
        private int totalSavedVideos;
        private MjpegAviWriter video;
        private DateTime videoRetryTime = DateTime.MinValue;
        private DateTime finishRetryTime = DateTime.MinValue;
        private string lastImageError;
        private string lastVideoError;
        private DateTime lastNearMissLog = DateTime.MinValue;
        private double nearMissPeak;
        private bool diskIsFull;
        private DateTime nearMissPeakTime;

        /// <param name="clock">
        /// The time of the images; by default UTC, so the change of the daylight saving time does not matter. The files get their names from the local time.
        /// </param>
        public CameraMotionRecorder(RecorderCamera camera, MotionRecordingOptions options, IMotionMeter motionMeter, ILogger logger, Func<DateTime> clock = null)
        {
            this.camera = camera ?? throw new ArgumentNullException(nameof(camera));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.motionMeter = motionMeter ?? throw new ArgumentNullException(nameof(motionMeter));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.clock = clock ?? (() => DateTime.UtcNow);
            sampleInterval = TimeSpan.FromSeconds(1 / options.ImagesPerSecond);
            CameraFolder = options.GetCameraFolder(camera);
        }

        /// <summary>The images of this camera are saved under this folder, in yyyy-MM-dd day folders (the retention cleans them), see <see cref="MotionRecordingOptions.GetCameraFolder"/>.</summary>
        public string CameraFolder { get; }

        /// <summary>After the start of a stream (and after every reconnect) its images are not motion for this long, see <see cref="ProcessFrame"/>.</summary>
        public TimeSpan WarmUp { get; set; } = DefaultWarmUp;

        /// <summary>The free bytes of the disk of a folder; null when it is not known (e.g. a network folder).</summary>
        public Func<string, long?> FreeSpace { get; set; } = GetFreeSpace;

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

        private bool SaveVideo => options.SaveVideo || camera.Continuous;

        /// <summary>The images have to be written now, not only remembered.</summary>
        private bool IsRecording => motion || camera.Continuous;

        /// <summary>
        /// Processes one image of the stream. Called for every image: all of them can go into the video, only <see cref="MotionRecordingOptions.ImagesPerSecond"/>
        /// are compared (and saved as images).
        /// </summary>
        public void ProcessFrame(byte[] jpeg)
        {
            var now = clock();
            if (lastFrameTime - now > MaxClockCorrection)
            {
                ClockSetBack(lastFrameTime - now);
            }
            else if (now - lastFrameTime > MaxTimeBetweenImages)
            {
                // An AVI has one frame rate: with the clock set forward in it, every image of the video would be shown for seconds. It goes on in a new one.
                CloseVideo();
            }
            lastFrameTime = now;

            FinishUnfinishedVideos(now);
            if (SaveVideo)
            {
                var frame = new KeyValuePair<DateTime, byte[]>(now, jpeg);
                if (video == null || !WriteVideoFrame(frame))
                {
                    RememberVideoFrame(frame);
                    if (IsRecording && now >= videoRetryTime && (motion || HasFreeSpace(now)))
                    {
                        WriteRememberedVideoFrames();
                    }
                    if (video == null)
                    {
                        ForgetOldSounds(now);
                    }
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

        /// <summary>
        /// A piece of the sound of the camera (16-bit samples, <see cref="NetwaveSoundReader.SampleRate"/>) that has just arrived, for the videos. It can be called from any thread.
        /// </summary>
        /// <param name="late">How much later it arrived than it should have.</param>
        public void AddSound(byte[] samples, TimeSpan late)
        {
            if (!SaveVideo)
            {
                return;
            }

            sounds.Enqueue(new KeyValuePair<DateTime, byte[]>(clock() - late, samples));
            if (sounds.Count > MaxWaitingSounds)
            {
                _ = sounds.TryDequeue(out _);
            }
        }

        /// <summary>Without a video only the sound of the remembered images is needed: it is the beginning of the next video.</summary>
        private void ForgetOldSounds(DateTime now)
        {
            var first = videoFramesBeforeMotion.Count > 0 ? videoFramesBeforeMotion.Peek().Key : now;
            while (sounds.TryPeek(out var sound) && sound.Key < first)
            {
                _ = sounds.TryDequeue(out _);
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
                logger.LogInformation($"Change of {nearMissPeak.ToString("0.00", CultureInfo.InvariantCulture)}% on camera {CameraDescription} at {ToLocalTime(nearMissPeakTime).ToString("HH:mm:ss", CultureInfo.InvariantCulture)}, " +
                    $"not motion: its threshold is {options.MinimumChangedPercent.ToString(CultureInfo.InvariantCulture)}% changed (MinimumChangedPercent).");
                lastNearMissLog = now;
                nearMissPeak = 0;
            }
        }

        /// <summary>
        /// The clock was set back: without this nothing would be compared until it reaches
        /// the time of the last image again. A motion in progress ends, and goes on as a new one with the new time.
        /// </summary>
        private void ClockSetBack(TimeSpan difference)
        {
            logger.LogInformation($"The clock was set back by {difference}, the recording of camera {CameraDescription} goes on with the new time.");
            if (motion)
            {
                EndMotion();
            }
            CloseVideo();
            imagesBeforeMotion.Clear();
            videoFramesBeforeMotion.Clear();
            sounds.Clear();
            lastSampleTime = DateTime.MinValue;
            lastNearMissLog = DateTime.MinValue;
            videoRetryTime = DateTime.MinValue;
            finishRetryTime = DateTime.MinValue;
            warmUpEnd -= difference;
            Tracker?.ClockSetBack(difference);
        }

        /// <summary>The stream was lost: a motion in progress ends, and the next image is not compared to an image from before the outage.</summary>
        public void StreamLost()
        {
            if (motion)
            {
                EndMotion();
            }
            CloseVideo();
            imagesBeforeMotion.Clear();
            videoFramesBeforeMotion.Clear();
            sounds.Clear();
            motionMeter.Reset();
            lastSampleTime = DateTime.MinValue;
            warmUpEnd = null;
            FinishUnfinishedVideos(clock());
        }

        /// <summary>A video in progress is finished (the recording stops).</summary>
        public void Dispose()
        {
            CloseVideo();
            FinishUnfinishedVideos(DateTime.MaxValue);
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

            if (SaveVideo)
            {
                // The video starts with the images before the motion; the current image is the last of them.
                WriteRememberedVideoFrames();
            }
        }

        private void EndMotion()
        {
            motion = false;
            imagesAfterMotionLeft = 0;
            if (SaveVideo && video == null)
            {
                // The video could not be written until now: the last chance to save the end of the motion.
                WriteRememberedVideoFrames();
            }
            var videoInfo = video != null ? $", video: {video.Path} ({video.Frames} images, {video.Duration.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s)" : String.Empty;
            if (!camera.Continuous)
            {
                CloseVideo();
            }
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

        private void RememberVideoFrame(KeyValuePair<DateTime, byte[]> frame)
        {
            videoFramesBeforeMotion.Enqueue(frame);
            var first = frame.Key - (IsRecording && options.VideoBeforeMotion < VideoRetryBuffer ? VideoRetryBuffer : options.VideoBeforeMotion);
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

            var path = GetPath(image.Key, ".jpg");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, image.Value);
                savedImages++;
                totalSavedImages++;
                lastImageError = null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ReportSaveError(ref lastImageError, path, ex);
            }
        }

        /// <summary>Stops at the first image that cannot be written, the images from there are kept for the next attempt.</summary>
        private void WriteRememberedVideoFrames()
        {
            while (videoFramesBeforeMotion.Count > 0 && WriteVideoFrame(videoFramesBeforeMotion.Peek()))
            {
                videoFramesBeforeMotion.Dequeue();
            }
        }

        /// <summary>
        /// Opens the video at its first image, and continues it in a new file when it became too long, or the size of the picture changed
        /// (e.g. the window of a program that is recorded, or the settings of the camera).
        /// False when the image cannot be written: the video is closed, and a new one can be started from <see cref="videoRetryTime"/>.
        /// </summary>
        private bool WriteVideoFrame(KeyValuePair<DateTime, byte[]> frame)
        {
            if (video != null && (video.Duration >= TimeSpan.FromMinutes(options.MaxVideoMinutes) || video.Length >= MaxVideoBytes || !video.Accepts(frame.Value)))
            {
                CloseVideo();
                if (!motion && camera.Continuous && !HasFreeSpace(frame.Key))
                {
                    return false;
                }
            }

            string path = null;
            try
            {
                if (video == null)
                {
                    path = GetPath(frame.Key, ".avi");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    video = new MjpegAviWriter(path, camera.Sound ? NetwaveSoundReader.SampleRate : 0);
                }

                path = video.Path;
                video.WriteFrame(frame.Value, frame.Key);
                while (sounds.TryDequeue(out var sound))
                {
                    video.WriteSound(sound.Value, sound.Key);
                }
                lastVideoError = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ReportSaveError(ref lastVideoError, path, ex);
                CloseVideo();
                // Counted from the end of the attempt: a network folder that is away can answer slowly.
                videoRetryTime = clock() + VideoRetryInterval;
                return false;
            }
        }

        /// <summary>For a new video of the continuous recording. A full disk is asked again after <see cref="FinishRetryInterval"/>: the retention may have deleted old videos.</summary>
        private bool HasFreeSpace(DateTime now)
        {
            var isFull = FreeSpace(CameraFolder) < MinFreeBytesForContinuous;
            if (isFull)
            {
                videoRetryTime = now + FinishRetryInterval;
            }

            if (isFull != diskIsFull)
            {
                diskIsFull = isFull;
                if (isFull)
                {
                    logger.LogError($"Camera {CameraDescription} is not recorded continuously now: the disk of {CameraFolder} has less than {MinFreeBytesForContinuous >> 30} GB free. Its motion is still recorded.");
                }
                else
                {
                    logger.LogInformation($"Camera {CameraDescription} is recorded continuously again, the disk has enough free space.");
                }
            }

            return !isFull;
        }

        private static long? GetFreeSpace(string folder)
        {
            try
            {
                return new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
            {
                return null;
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
            // Without an image there is nothing to save, and the next video may have the same name.
            if (!TryFinish(finished) && finished.Frames > 0)
            {
                unfinishedVideos.Add(finished, 1);
                finishRetryTime = clock() + FinishRetryInterval;
            }
        }

        private bool TryFinish(MjpegAviWriter finished)
        {
            try
            {
                finished.Dispose();
                if (finished.Frames > 0)
                {
                    totalSavedVideos++;
                }
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                ReportSaveError(ref lastVideoError, finished.Path, ex);
                return false;
            }
        }

        /// <summary>Tries the videos again that could not be finished: what was written of them is not lost when the disk is available again.</summary>
        private void FinishUnfinishedVideos(DateTime now)
        {
            if (unfinishedVideos.Count == 0 || now < finishRetryTime)
            {
                return;
            }

            foreach (var item in unfinishedVideos.ToList())
            {
                if (TryFinish(item.Key))
                {
                    _ = unfinishedVideos.Remove(item.Key);
                    logger.LogInformation($"Motion recording of camera {CameraDescription}: the interrupted video is finished: {item.Key.Path} ({item.Key.Frames} images).");
                }
                else if (item.Value >= MaxFinishAttempts)
                {
                    _ = unfinishedVideos.Remove(item.Key);
                    logger.LogError($"Motion recording of camera {CameraDescription}: the video {item.Key.Path} cannot be finished, it stays {MjpegAviWriter.PartialExtension}.");
                }
                else
                {
                    unfinishedVideos[item.Key] = item.Value + 1;
                }
            }
            finishRetryTime = clock() + FinishRetryInterval;
        }

        private static DateTime ToLocalTime(DateTime time)
        {
            return time.Kind == DateTimeKind.Utc ? time.ToLocalTime() : time;
        }

        private string GetPath(DateTime time, string extension)
        {
            var localTime = ToLocalTime(time);
            return Path.Combine(CameraFolder, localTime.ToString(MotionRecordingRetention.DayFolderFormat, CultureInfo.InvariantCulture),
                localTime.ToString("HH-mm-ss.fff", CultureInfo.InvariantCulture) + extension);
        }

        /// <summary>A full or missing disk is logged once, not for every image (the message of the exception holds the path, it differs every time).</summary>
        private void ReportSaveError(ref string lastError, string path, Exception exception)
        {
            var error = $"{exception.GetType().Name} {exception.HResult}";
            if (lastError != error)
            {
                lastError = error;
                logger.LogError($"Motion recording of camera {CameraDescription} cannot save {path}: {exception.Message}");
            }
        }
    }
}
