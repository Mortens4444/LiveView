using Database.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Settings of the motion recording, read from the appSettings of the config file (keys starting with "MotionRecording.").
    /// A camera image is compared to the previous one: when the changed area is bigger than <see cref="MinimumChangedPercent"/>,
    /// it is motion and the images are saved to <see cref="Folder"/>.
    /// </summary>
    public class MotionRecordingOptions
    {
        public const string FolderKey = "MotionRecording.Folder";
        public const string CameraIdsKey = "MotionRecording.CameraIds";
        public const string RetentionDaysKey = "MotionRecording.RetentionDays";
        public const string ImagesPerSecondKey = "MotionRecording.ImagesPerSecond";
        public const string ImagesBeforeMotionKey = "MotionRecording.ImagesBeforeMotion";
        public const string ImagesAfterMotionKey = "MotionRecording.ImagesAfterMotion";
        public const string NoiseThresholdKey = "MotionRecording.NoiseThreshold";
        public const string CompensateBrightnessKey = "MotionRecording.CompensateBrightness";
        public const string MinimumChangedPercentKey = "MotionRecording.MinimumChangedPercent";

        /// <summary>The images are saved to Folder\camera name\yyyy-MM-dd\HH-mm-ss.fff.jpg.</summary>
        public string Folder { get; set; } = String.Empty;

        /// <summary>The cameras to record (comma separated ids in the config). Empty: the motion recording is off.</summary>
        public IReadOnlyList<int> CameraIds { get; set; } = Array.Empty<int>();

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

        public bool IsEnabled => CameraIds.Count > 0 && !String.IsNullOrWhiteSpace(Folder);

        public static MotionRecordingOptions FromConfig()
        {
            var defaults = new MotionRecordingOptions();
            return new MotionRecordingOptions
            {
                Folder = AppConfig.GetString(FolderKey, defaults.Folder).Trim(),
                CameraIds = ParseIds(AppConfig.GetString(CameraIdsKey)),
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
            return $"folder: {Folder}, cameras: {String.Join(", ", CameraIds)}, retention: {RetentionDays} days, {ImagesPerSecond.ToString(CultureInfo.InvariantCulture)} images/s, " +
                $"{ImagesBeforeMotion} images before and {ImagesAfterMotion} after motion, noise threshold: {NoiseThreshold}, brightness compensation: {CompensateBrightness}, " +
                $"motion above {MinimumChangedPercent.ToString(CultureInfo.InvariantCulture)}% changed";
        }

        /// <summary>The config values are always written with a decimal point, independently of the culture of the machine.</summary>
        private static double GetDouble(string key, double defaultValue)
        {
            var value = AppConfig.GetString(key);
            return Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ? result : defaultValue;
        }

        private static IReadOnlyList<int> ParseIds(string value)
        {
            return (value ?? String.Empty)
                .Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(id => Int32.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cameraId) ? cameraId : (int?)null)
                .Where(id => id.HasValue)
                .Select(id => id.Value)
                .Distinct()
                .ToList();
        }
    }
}
