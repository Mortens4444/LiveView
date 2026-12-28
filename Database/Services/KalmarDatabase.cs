using Dapper;
using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Database.Services;

/// <summary>The list of the wanted license plates in the database of Kalmar, when it is on the SQL Server of LiveView. It is only read.</summary>
public static class KalmarDatabase
{
    private const string DatabaseName = "Kalmar";

    /// <summary>The plates (as police.hu writes them) and the time of their last update (UTC); null when there is no such list.</summary>
    public static (IReadOnlyCollection<string> LicensePlates, DateTime UpdatedAt)? ReadWantedLicensePlates()
    {
        if (DatabaseInitializer.IsInMemoryStorage || String.IsNullOrEmpty(DatabaseInitializer.ConnectionString))
        {
            return null;
        }

        try
        {
            var connectionString = new SqlConnectionStringBuilder(DatabaseInitializer.ConnectionString) { InitialCatalog = DatabaseName }.ConnectionString;
            using (var connection = new SqlConnection(connectionString))
            {
                var updatedAt = connection.QuerySingle<DateTime?>("SELECT MAX(LastSeenAt) FROM WantedVehiclePlates");
                return updatedAt == null
                    ? null
                    : (connection.Query<string>("SELECT OriginalPlate FROM WantedVehiclePlates").ToList(), DateTime.SpecifyKind(updatedAt.Value, DateTimeKind.Utc));
            }
        }
        catch (SqlException)
        {
            // There is no Kalmar on this server, or the user of LiveView may not read it.
            return null;
        }
    }
}
