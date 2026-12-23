using System;
using System.Globalization;
using System.IO;

namespace LiveView.Recording
{
    /// <summary>
    /// The motion recording settings common to the cameras (the "MotionRecording" part of recorder.json).
    /// A camera image is compared to the previous one: when the changed area is bigger than <see cref="MinimumChangedPercent"/>,
    /// it is motion and the images are saved.
    /// </summary>
    public sealed class MotionRecordingOptions
    {
        /// <summary>The images of a camera without an own folder go to Folder\camera name\yyyy-MM-dd\, see <see cref="GetCameraFolder"/>.</summary>
        public string Folder { get; set; } = String.Empty;

        /// <summary>Days whose images and videos are kept (today included), older day folders are deleted.</summary>
        public int RetentionDays { get; set; } = 7;

        /// <summary>How many images are compared (and saved during motion) per second. The other frames of the stream are skipped.</summary>
        public double ImagesPerSecond { get; set; } = 2;

        /// <summary>How many images before the motion are saved too.</summary>
        public int ImagesBeforeMotion { get; set; } = 10;

        /// <summary>How many images are still saved after the last image with motion.</summary>
        public int ImagesAfterMotion { get; set; } = 20;

        /// <summary>A pixel is changed when its brightness (0-255) differs more than this from the previous image (sensor noise is below it).</summary>
        public int NoiseThreshold { get; set; } = 25;

        /// <summary>When true, a change of the whole picture's brightness (automatic exposure, a light switched on) is not motion.</summary>
        public bool CompensateBrightness { get; set; } = true;

        /// <summary>The image has motion when more than this percent of its pixels changed.</summary>
        public double MinimumChangedPercent { get; set; } = 1.5;

        /// <summary>The compared images of a motion (<see cref="ImagesPerSecond"/>) are saved as JPEG files (HH-mm-ss.fff.jpg) too, besides the video.</summary>
        public bool SaveImages { get; set; }

        /// <summary>
        /// Every image of a motion, as the camera sent it, is saved as a video (HH-mm-ss.fff.avi, Motion JPEG), from <see cref="VideoSecondsBeforeMotion"/>
        /// before the motion to <see cref="ImagesAfterMotion"/> / <see cref="ImagesPerSecond"/> seconds after it.
        /// </summary>
        public bool SaveVideo { get; set; } = true;

        /// <summary>The video starts this many seconds before the motion was detected.</summary>
        public double VideoSecondsBeforeMotion { get; set; } = 1;

        /// <summary>A longer motion is saved in several videos of this length.</summary>
        public int MaxVideoMinutes { get; set; } = 10;

        /// <summary>The video starts this long before the motion.</summary>
        public TimeSpan VideoBeforeMotion => TimeSpan.FromSeconds(VideoSecondsBeforeMotion);

        /// <summary>
        /// The folder of the day folders of <paramref name="camera"/>: its own <see cref="RecorderCamera.Folder"/>, or Folder\camera name.
        /// Empty when neither is set: the camera cannot be recorded.
        /// </summary>
        public string GetCameraFolder(RecorderCamera camera)
        {
            if (camera == null)
            {
                throw new ArgumentNullException(nameof(camera));
            }

            if (!String.IsNullOrWhiteSpace(camera.Folder))
            {
                return camera.Folder.Trim();
            }

            return String.IsNullOrWhiteSpace(Folder) ? String.Empty : Path.Combine(Folder.Trim(), camera.FolderName);
        }

        /// <summary>
        /// The options <paramref name="camera"/> is recorded with: these, with the motion thresholds of the camera where it has its own
        /// (<see cref="RecorderCamera.MinimumChangedPercent"/>, <see cref="RecorderCamera.NoiseThreshold"/>). A copy; these options stay unchanged.
        /// </summary>
        public MotionRecordingOptions ForCamera(RecorderCamera camera)
        {
            if (camera == null)
            {
                throw new ArgumentNullException(nameof(camera));
            }

            var cameraOptions = (MotionRecordingOptions)MemberwiseClone();
            cameraOptions.MinimumChangedPercent = camera.MinimumChangedPercent ?? MinimumChangedPercent;
            cameraOptions.NoiseThreshold = camera.NoiseThreshold ?? NoiseThreshold;
            return cameraOptions.Normalize();
        }

        /// <summary>Values out of their range are replaced with the nearest valid value.</summary>
        public MotionRecordingOptions Normalize()
        {
            Folder = Folder?.Trim() ?? String.Empty;
            RetentionDays = Math.Max(1, RetentionDays);
            ImagesPerSecond = Double.IsNaN(ImagesPerSecond) ? 2 : Math.Max(0.1, Math.Min(30, ImagesPerSecond));
            ImagesBeforeMotion = Math.Max(0, ImagesBeforeMotion);
            ImagesAfterMotion = Math.Max(0, ImagesAfterMotion);
            NoiseThreshold = Math.Max(1, Math.Min(255, NoiseThreshold));
            MinimumChangedPercent = Double.IsNaN(MinimumChangedPercent) ? 1.5 : Math.Max(0, Math.Min(100, MinimumChangedPercent));
            MaxVideoMinutes = Math.Max(1, Math.Min(120, MaxVideoMinutes));
            VideoSecondsBeforeMotion = Double.IsNaN(VideoSecondsBeforeMotion) ? 1 : Math.Max(0, Math.Min(60, VideoSecondsBeforeMotion));
            return this;
        }

        public override string ToString()
        {
            return $"default folder: {(String.IsNullOrWhiteSpace(Folder) ? "none" : Folder)}, retention: {RetentionDays} days, {ImagesPerSecond.ToString(CultureInfo.InvariantCulture)} images/s, " +
                $"{ImagesBeforeMotion} images before and {ImagesAfterMotion} after motion, noise threshold: {NoiseThreshold}, brightness compensation: {CompensateBrightness}, " +
                $"motion above {MinimumChangedPercent.ToString(CultureInfo.InvariantCulture)}% changed, saved: {(SaveImages ? "images" : "no images")}, " +
                $"{(SaveVideo ? $"video (from {VideoSecondsBeforeMotion.ToString(CultureInfo.InvariantCulture)} s before the motion, at most {MaxVideoMinutes} minutes per file)" : "no video")}";
        }
    }
}
