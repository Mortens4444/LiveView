using Database.Services;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Mtf.Police.Database;
using Mtf.Police.Services;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;
using System.Threading;

namespace LiveView.Services
{
    /// <summary>The lists of police.hu in a database of their own, which other programs (e.g. Kalmar) use too.</summary>
    public static class PoliceLists
    {
        public const string ConnectionStringName = "PoliceConnectionString";

        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);
        private static readonly TimeSpan BusyDelay = TimeSpan.FromSeconds(30);
        private const int MaxBusyDelays = 30;

        private static readonly Lazy<PoliceDatabase> SharedDatabase = new Lazy<PoliceDatabase>(() => ConnectionString == null ? null : new PoliceDatabase(ConnectionString));

        /// <summary>Null when LiveView works without an SQL Server, and no other one is given for the lists.</summary>
        public static PoliceDatabase Current => SharedDatabase.Value;

        /// <summary>The one in the configuration file; without it, the database called Police beside the one of LiveView.</summary>
        public static string ConnectionString
        {
            get
            {
                var configured = ConfigurationManager.ConnectionStrings[ConnectionStringName]?.ConnectionString;
                if (!String.IsNullOrWhiteSpace(configured))
                {
                    return configured;
                }

                return DatabaseInitializer.IsInMemoryStorage || String.IsNullOrEmpty(DatabaseInitializer.ConnectionString)
                    ? null
                    : PoliceDatabase.GetDefaultConnectionString(DatabaseInitializer.ConnectionString);
            }
        }

        /// <summary>For <see cref="WantedPlateCache"/>, on a background thread: see the other one.</summary>
        public static (IReadOnlyCollection<string> Plates, DateTime UpdatedAtUtc)? GetWantedPlates(ILogger logger)
        {
            return GetWantedPlates(Current, new KoralService(), logger, BusyDelay);
        }

        /// <summary>
        /// The wanted plates as police.hu writes them. A list that is older than a day is updated first (about 6 minutes), so the other programs do not have to download it.
        /// Null when the database cannot be used: LiveView downloads the list for itself then.
        /// </summary>
        /// <param name="busyDelay">The pause before the list is read again while another program is updating it.</param>
        public static (IReadOnlyCollection<string> Plates, DateTime UpdatedAtUtc)? GetWantedPlates(PoliceDatabase database, Mtf.Police.Interfaces.IKoralService koralService, ILogger logger, TimeSpan busyDelay, TimeSpan? pageDelay = null)
        {
            if (database == null)
            {
                return null;
            }

            try
            {
                for (var attempt = 0; ; attempt++)
                {
                    var list = database.ReadPlatesAsync().GetAwaiter().GetResult();
                    if (DateTime.UtcNow - list.UpdatedAt < MaxAge)
                    {
                        // The plates that are not on the list any more are older.
                        return (list.Items.Where(plate => plate.LastSeenAt >= list.UpdatedAt).Select(plate => plate.OriginalPlate).ToList(), list.UpdatedAt.Value);
                    }

                    try
                    {
                        database.UpdatePlatesAsync(koralService, pageDelay: pageDelay).GetAwaiter().GetResult();
                    }
                    catch (WantedListBusyException) when (attempt < MaxBusyDelays)
                    {
                        Thread.Sleep(busyDelay);
                    }
                }
            }
            catch (Exception ex) when (ex is SqlException or TimeoutException)
            {
                logger.LogError(ex, "The database of the wanted license plates cannot be used.");
                return null;
            }
        }
    }
}
