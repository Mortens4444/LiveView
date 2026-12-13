using Database.Models;
using Database.Services;
using System;
using System.Globalization;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Settings of the motion recording, read from the appSettings of the config file (keys starting with "MotionRecording.").
    /// Which cameras are recorded, and where, is set on the camera properties form (<see cref="Camera.MotionRecording"/>,
    /// <see cref="Camera.MotionRecordingFolder"/>); these settings are common to all of them.
    /// A camera image is compared to the previous one: when the changed area is bigger than <see cref="MinimumChangedPercent"/>,
    /// it is motion and the images are saved.
    /// </summary>
    public class MotionRecordingOptions
    {
        public const string FolderKey = "MotionRecording.Folder";
        public const string RetentionDaysKey = "MotionRecording.RetentionDays";
        public const string ImagesPerSecondKey = "MotionRecording.ImagesPerSecond";
        public const string ImagesBeforeMotionKey = "MotionRecording.ImagesBeforeMotion";
        public const string ImagesAfterMotionKey = "MotionRecording.ImagesAfterMotion";
        public const string NoiseThresholdKey = "MotionRecording.NoiseThreshold";
        public const string CompensateBrightnessKey = "MotionRecording.CompensateBrightness";
        public const string MinimumChangedPercentKey = "MotionRecording.MinimumChangedPercent";

        /// <summary>The folder of the cameras that have no own folder (<see cref="Camera.MotionRecordingFolder"/>), see <see cref="GetFolder"/>.</summary>
        public string Folder { get; set; } = String.Empty;

        /// <summary>Days whose images are kept (today included), older day folders are deleted.</summary>
        public int RetentionDays { get; set; } = 3;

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

        /// <summary>
        /// The images of <paramref name="camera"/> are saved to folder\camera name\yyyy-MM-dd\HH-mm-ss.fff.jpg, where folder is the camera's own
        /// folder or, when it has none, <see cref="Folder"/>. Empty when neither is set: the camera cannot be recorded.
        /// </summary>
        public string GetFolder(Camera camera)
        {
            if (camera == null)
            {
                throw new ArgumentNullException(nameof(camera));
            }

            return String.IsNullOrWhiteSpace(camera.MotionRecordingFolder) ? Folder : camera.MotionRecordingFolder.Trim();
        }

        public static MotionRecordingOptions FromConfig()
        {
            var defaults = new MotionRecordingOptions();
            return new MotionRecordingOptions
            {
                Folder = AppConfig.GetString(FolderKey, defaults.Folder).Trim(),
                RetentionDays = Math.Max(1, AppConfig.GetInt32(RetentionDaysKey, defaults.RetentionDays)),
                ImagesPerSecond = Math.Max(0.1, GetDouble(ImagesPerSecondKey, defaults.ImagesPerSecond)),
                ImagesBeforeMotion = Math.Max(0, AppConfig.GetInt32(ImagesBeforeMotionKey, defaults.ImagesBeforeMotion)),
                ImagesAfterMotion = Math.Max(0, AppConfig.GetInt32(ImagesAfterMotionKey, defaults.ImagesAfterMotion)),
                NoiseThreshold = Math.Max(1, Math.Min(255, AppConfig.GetInt32(NoiseThresholdKey, defaults.NoiseThreshold))),
                CompensateBrightness = AppConfig.GetBoolean(CompensateBrightnessKey, defaults.CompensateBrightness),
                MinimumChangedPercent = Math.Max(0, GetDouble(MinimumChangedPercentKey, defaults.MinimumChangedPercent))
            };
        }

        public override string ToString()
        {
            return $"default folder: {(String.IsNullOrWhiteSpace(Folder) ? "none" : Folder)}, retention: {RetentionDays} days, {ImagesPerSecond.ToString(CultureInfo.InvariantCulture)} images/s, " +
                $"{ImagesBeforeMotion} images before and {ImagesAfterMotion} after motion, noise threshold: {NoiseThreshold}, brightness compensation: {CompensateBrightness}, " +
                $"motion above {MinimumChangedPercent.ToString(CultureInfo.InvariantCulture)}% changed";
        }

        /// <summary>The config values are always written with a decimal point, independently of the culture of the machine.</summary>
        private static double GetDouble(string key, double defaultValue)
        {
            var value = AppConfig.GetString(key);
            return Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ? result : defaultValue;
        }
    }
}
