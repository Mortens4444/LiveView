using Database.Models;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Records the motion of one camera from the images its <see cref="CameraStreamReader"/> passes to it:
    /// <see cref="MotionRecordingOptions.ImagesPerSecond"/> images per second are compared to the previous one, and while there is motion
    /// they are saved, together with the images before the motion and after its end. The images are saved as the camera sent them (no re-encoding).
    /// Only the cameras whose properties ask for it (<see cref="Camera.MotionRecording"/>) have one; the other cameras are only shown.
    /// </summary>
    public sealed class CameraMotionRecorder
    {
        private readonly Camera camera;
        private readonly MotionRecordingOptions options;
        private readonly IMotionMeter motionMeter;
        private readonly ILogger logger;
        private readonly Func<DateTime> clock;
        private readonly TimeSpan sampleInterval;
        private readonly Queue<KeyValuePair<DateTime, byte[]>> imagesBeforeMotion = new Queue<KeyValuePair<DateTime, byte[]>>();

        private DateTime lastSampleTime = DateTime.MinValue;
        private bool motion;
        private int imagesAfterMotionLeft;
        private int savedImages;
        private int totalSavedImages;
        private string lastSaveError;

        public CameraMotionRecorder(Camera camera, MotionRecordingOptions options, IMotionMeter motionMeter, ILogger logger, Func<DateTime> clock = null)
        {
            this.camera = camera ?? throw new ArgumentNullException(nameof(camera));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.motionMeter = motionMeter ?? throw new ArgumentNullException(nameof(motionMeter));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.clock = clock ?? (() => DateTime.Now);
            sampleInterval = TimeSpan.FromSeconds(1 / options.ImagesPerSecond);
            RootFolder = options.GetFolder(camera);
            CameraFolder = Path.Combine(RootFolder, GetFolderName(camera));
        }

        /// <summary>The images of this camera are saved under this folder, in yyyy-MM-dd day folders.</summary>
        public string CameraFolder { get; }

        /// <summary>The folder that holds <see cref="CameraFolder"/> (the retention cleans it), see <see cref="MotionRecordingOptions.GetFolder"/>.</summary>
        public string RootFolder { get; }

        /// <summary>True while a motion is being saved.</summary>
        public bool Motion => motion;

        /// <summary>Images saved since the start.</summary>
        public int SavedImages => totalSavedImages;

        private string CameraDescription => $"'{camera.CameraName}' (id: {camera.Id})";

        /// <summary>Processes one image of the stream. Called for every image, only <see cref="MotionRecordingOptions.ImagesPerSecond"/> are used.</summary>
        public void ProcessFrame(byte[] jpeg)
        {
            var now = clock();
            if (now - lastSampleTime < sampleInterval)
            {
                return;
            }
            lastSampleTime = now;

            var changedPercent = motionMeter.Measure(jpeg);
            if (!changedPercent.HasValue)
            {
                return;
            }

            if (changedPercent.Value > options.MinimumChangedPercent)
            {
                if (!motion)
                {
                    motion = true;
                    savedImages = 0;
                    logger.LogInformation($"Motion on camera {CameraDescription} ({changedPercent.Value.ToString("0.0", CultureInfo.InvariantCulture)}% changed), images are saved to {CameraFolder}.");
                    while (imagesBeforeMotion.Count > 0)
                    {
                        Save(imagesBeforeMotion.Dequeue());
                    }
                }

                imagesAfterMotionLeft = options.ImagesAfterMotion;
                Save(new KeyValuePair<DateTime, byte[]>(now, jpeg));
            }
            else if (motion && imagesAfterMotionLeft > 0)
            {
                Save(new KeyValuePair<DateTime, byte[]>(now, jpeg));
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
                RememberImageBeforeMotion(new KeyValuePair<DateTime, byte[]>(now, jpeg));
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
            motionMeter.Reset();
            lastSampleTime = DateTime.MinValue;
        }

        /// <summary>Camera name usable as a folder name (invalid characters replaced), or "Camera id" when it has no name.</summary>
        public static string GetFolderName(Camera camera)
        {
            if (camera == null)
            {
                throw new ArgumentNullException(nameof(camera));
            }

            var name = String.IsNullOrWhiteSpace(camera.CameraName) ? $"Camera {camera.Id}" : camera.CameraName.Trim();
            var invalidCharacters = Path.GetInvalidFileNameChars();
            return new String(name.Select(character => invalidCharacters.Contains(character) ? '_' : character).ToArray()).TrimEnd('.', ' ');
        }

        private void EndMotion()
        {
            motion = false;
            imagesAfterMotionLeft = 0;
            logger.LogInformation($"Motion on camera {CameraDescription} ended, {savedImages} images saved.");
        }

        private void RememberImageBeforeMotion(KeyValuePair<DateTime, byte[]> image)
        {
            if (options.ImagesBeforeMotion <= 0)
            {
                return;
            }

            imagesBeforeMotion.Enqueue(image);
            while (imagesBeforeMotion.Count > options.ImagesBeforeMotion)
            {
                imagesBeforeMotion.Dequeue();
            }
        }

        private void Save(KeyValuePair<DateTime, byte[]> image)
        {
            var dayFolder = Path.Combine(CameraFolder, image.Key.ToString(MotionRecordingRetention.DayFolderFormat, CultureInfo.InvariantCulture));
            var path = Path.Combine(dayFolder, image.Key.ToString("HH-mm-ss.fff", CultureInfo.InvariantCulture) + ".jpg");
            try
            {
                Directory.CreateDirectory(dayFolder);
                File.WriteAllBytes(path, image.Value);
                savedImages++;
                totalSavedImages++;
                lastSaveError = null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // A full or missing disk is logged once, not for every image.
                if (lastSaveError != ex.Message)
                {
                    lastSaveError = ex.Message;
                    logger.LogError($"Motion recording of camera {CameraDescription} cannot save {path}: {ex.Message}");
                }
            }
        }
    }
}
