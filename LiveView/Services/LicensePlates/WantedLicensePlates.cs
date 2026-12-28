using Database.Enums;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Services.LicensePlates
{
    /// <summary>
    /// The wanted license plates on this computer. The list of Kalmar is used while it is fresh, otherwise the list of police.hu is downloaded once a day
    /// and kept in a file. The plates that the cameras see are compared with it here.
    /// </summary>
    public sealed class WantedLicensePlates
    {
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);
        private static readonly TimeSpan RetryAfter = TimeSpan.FromHours(1);

        /// <summary>The cameras are not read meanwhile.</summary>
        private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(10);

        private readonly PoliceWantedPlates police;
        private readonly Func<(List<string> LicensePlates, DateTime UpdatedAt)?> readKalmar;
        private readonly string fileName;
        private readonly ILogger logger;
        private readonly object sync = new object();
        private HashSet<string> plates = new HashSet<string>();
        private DateTime nextUpdate;
        private Task update = Task.CompletedTask;

        public WantedLicensePlates(PoliceWantedPlates police, Func<(List<string> LicensePlates, DateTime UpdatedAt)?> readKalmar, string fileName, ILogger logger)
        {
            this.police = police;
            this.readKalmar = readKalmar;
            this.fileName = fileName;
            this.logger = logger;
            if (File.Exists(fileName))
            {
                plates = new HashSet<string>(File.ReadAllLines(fileName));
                UpdatedAt = File.GetLastWriteTimeUtc(fileName);
                nextUpdate = UpdatedAt.Value + MaxAge;
            }
        }

        public static string DefaultFileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sziltech", "LiveView", "WantedLicensePlates.txt");

        public int Count => plates.Count;

        /// <summary>UTC; null when there is no list yet.</summary>
        public DateTime? UpdatedAt { get; private set; }

        public bool IsUpdating => !update.IsCompleted;

        /// <summary>Why the last update failed; null when it did not.</summary>
        public string Error { get; private set; }

        public bool Contains(string licensePlate)
        {
            return plates.Contains(licensePlate);
        }

        /// <summary>Starts an update in the background when the list is old.</summary>
        public void KeepUpToDate()
        {
            if (DateTime.UtcNow >= nextUpdate)
            {
                _ = UpdateAsync();
            }
        }

        /// <summary>It never fails, see <see cref="Error"/>. Only one update runs at a time.</summary>
        public Task UpdateAsync()
        {
            lock (sync)
            {
                if (update.IsCompleted)
                {
                    update = Task.Run(RunUpdateAsync);
                }

                return update;
            }
        }

        private async Task RunUpdateAsync()
        {
            try
            {
                var kalmar = readKalmar();
                if (kalmar.HasValue && DateTime.UtcNow - kalmar.Value.UpdatedAt < MaxAge)
                {
                    Use(new HashSet<string>(kalmar.Value.LicensePlates), kalmar.Value.UpdatedAt);
                }
                else
                {
                    Use(await police.DownloadAsync().ConfigureAwait(false), DateTime.UtcNow);
                }

                Error = null;
                logger.LogInformation($"The list of the wanted license plates has been updated: {Count} plates.");
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                Error = ex.Message;
                nextUpdate = DateTime.UtcNow + RetryAfter;
                logger.LogError(ex, "The list of the wanted license plates could not be updated.");
            }
        }

        private void Use(HashSet<string> newPlates, DateTime updatedAt)
        {
            plates = newPlates;
            UpdatedAt = updatedAt;
            nextUpdate = updatedAt + MaxAge;

            Directory.CreateDirectory(Path.GetDirectoryName(fileName));
            File.WriteAllLines(fileName, newPlates);
            File.SetLastWriteTimeUtc(fileName, updatedAt);
        }

        /// <summary>A plate of the list is asked from police.hu too: it may have been found since the last update.</summary>
        public async Task<LicensePlateStatus> CheckAsync(string licensePlate)
        {
            if (!Contains(licensePlate))
            {
                return LicensePlateStatus.NotWanted;
            }

            try
            {
                using (var timeout = new CancellationTokenSource(CheckTimeout))
                {
                    return await police.IsWantedAsync(licensePlate, timeout.Token).ConfigureAwait(false) ? LicensePlateStatus.Wanted : LicensePlateStatus.NotWanted;
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                logger.LogError(ex, "The police.hu page could not be asked about a wanted license plate.");
                return LicensePlateStatus.MayBeWanted;
            }
        }
    }
}
