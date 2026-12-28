using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Dto;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace LiveView.Services.LicensePlates
{
    /// <summary>
    /// Stores every license plate that is read, when it is turned on (off by default), and deletes them after the set number of days. The deletion goes on when it is turned off,
    /// so that nothing stays in the database. License plates are personal data: there is no way to keep them without a limit, and no picture is stored.
    /// Call it on the UI thread: the options are not thread safe, the database is used in the background.
    /// </summary>
    public sealed class SeenLicensePlateLog
    {
        public const int DefaultRetentionDays = 7;
        public const int MaxRetentionDays = 365;

        private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

        /// <summary>The same error is not logged again before this.</summary>
        private static readonly TimeSpan ErrorLogInterval = TimeSpan.FromHours(1);

        private readonly ISeenLicensePlateRepository repository;
        private readonly IGeneralOptionsRepository options;
        private readonly ILogger logger;
        private DateTime nextCleanup;
        private DateTime nextErrorLog;

        public SeenLicensePlateLog(ISeenLicensePlateRepository repository, IGeneralOptionsRepository options, ILogger logger)
        {
            this.repository = repository;
            this.options = options;
            this.logger = logger;
        }

        public bool IsEnabled => options.Get(Setting.StoreSeenLicensePlates, false);

        public int RetentionDays => Math.Clamp(options.Get(Setting.SeenLicensePlateRetentionDays, DefaultRetentionDays), 1, MaxRetentionDays);

        /// <summary>The older plates are deleted at once when the number of the days is less than before.</summary>
        public Task SaveSettingsAsync(bool enabled, int retentionDays)
        {
            options.Set(Setting.SeenLicensePlateRetentionDays, retentionDays);
            options.Set(Setting.StoreSeenLicensePlates, enabled);
            nextCleanup = DateTime.MinValue;
            return DeleteOldAsync();
        }

        /// <summary>Does nothing when it is turned off. An error is logged only: a wanted car has to be shown in any case.</summary>
        /// <returns>Whether it is stored.</returns>
        public async Task<bool> AddAsync(LicensePlateSighting sighting)
        {
            return IsEnabled && await TryAsync(() => repository.Insert(new SeenLicensePlate
            {
                SeenDate = sighting.TimeUtc,
                LicensePlate = sighting.LicensePlate,
                CameraId = sighting.CameraId,
                Confidence = sighting.Confidence,
                Status = sighting.Status
            }));
        }

        /// <summary>Deletes the plates that are older than <see cref="RetentionDays"/>. It can be called often, it works once in an hour.</summary>
        public async Task DeleteOldAsync()
        {
            var now = DateTime.UtcNow;
            if (now < nextCleanup)
            {
                return;
            }

            nextCleanup = now + CleanupInterval;
            var before = now.AddDays(-RetentionDays);
            await TryAsync(() => repository.DeleteBefore(before));
        }

        public IReadOnlyList<SeenLicensePlate> Find(string licensePlatePart, IEnumerable<int> cameraIds, int maxRows)
        {
            return repository.Find(licensePlatePart, cameraIds, maxRows);
        }

        public void DeleteAll()
        {
            repository.DeleteAll();
        }

        private async Task<bool> TryAsync(Action action)
        {
            try
            {
                await Task.Run(action);
                return true;
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                if (DateTime.UtcNow >= nextErrorLog)
                {
                    nextErrorLog = DateTime.UtcNow + ErrorLogInterval;
                    logger.LogError(ex, "The license plates cannot be stored or the old ones cannot be deleted (SeenLicensePlates table).");
                }

                return false;
            }
        }
    }
}
