using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LiveView.Recording
{
    /// <summary>
    /// Deletes the expired images of the motion recording: the yyyy-MM-dd day folders of a camera folder whose day is older than the retention.
    /// Only the .jpg files are deleted (then the folder, when it became empty), so nothing else put into the folder is lost.
    /// </summary>
    public static class MotionRecordingRetention
    {
        public const string DayFolderFormat = "yyyy-MM-dd";

        /// <summary>Returns the number of deleted images. <paramref name="cameraFolder"/> holds the day folders of one camera.</summary>
        public static int DeleteExpired(string cameraFolder, int retentionDays, DateTime now)
        {
            if (String.IsNullOrWhiteSpace(cameraFolder) || !Directory.Exists(cameraFolder))
            {
                return 0;
            }

            // With 3 days today and the two previous days are kept.
            var firstKeptDay = now.Date.AddDays(1 - Math.Max(1, retentionDays));
            var deleted = 0;
            foreach (var dayFolder in Directory.GetDirectories(cameraFolder))
            {
                if (!DateTime.TryParseExact(Path.GetFileName(dayFolder), DayFolderFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                    || day >= firstKeptDay)
                {
                    continue;
                }

                foreach (var image in Directory.GetFiles(dayFolder, "*.jpg"))
                {
                    File.Delete(image);
                    deleted++;
                }

                if (!Directory.EnumerateFileSystemEntries(dayFolder).Any())
                {
                    Directory.Delete(dayFolder);
                }
            }

            return deleted;
        }
    }
}
