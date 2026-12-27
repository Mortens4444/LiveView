using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LiveView.Recording
{
    /// <summary>
    /// Deletes the expired images and videos of the motion recording: the yyyy-MM-dd day folders of a camera folder whose day is older than the retention.
    /// Only the .jpg and .avi files (and unfinished videos) are deleted, then the folder when it became empty, so nothing else put into the folder is lost.
    /// </summary>
    public static class MotionRecordingRetention
    {
        public const string DayFolderFormat = "yyyy-MM-dd";

        private static readonly string[] Patterns = { "*.jpg", "*.avi", "*.avi" + MjpegAviWriter.PartialExtension };

        /// <summary>Returns the number of deleted files. <paramref name="cameraFolder"/> holds the day folders of one camera.</summary>
        /// <param name="onError">Called for a file or day folder that cannot be deleted (e.g. a video open in a player); the others are deleted all the same.</param>
        public static int DeleteExpired(string cameraFolder, int retentionDays, DateTime now, Action<Exception> onError = null)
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

                _ = TryDelete(() =>
                {
                    foreach (var file in Patterns.SelectMany(pattern => Directory.GetFiles(dayFolder, pattern)).Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (TryDelete(() => File.Delete(file), onError))
                        {
                            deleted++;
                        }
                    }

                    if (!Directory.EnumerateFileSystemEntries(dayFolder).Any())
                    {
                        Directory.Delete(dayFolder);
                    }
                }, onError);
            }

            return deleted;
        }

        private static bool TryDelete(Action delete, Action<Exception> onError)
        {
            try
            {
                delete();
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                onError?.Invoke(ex);
                return false;
            }
        }
    }
}
