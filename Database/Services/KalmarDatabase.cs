using Dapper;
using Database.Models;
using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Database.Services;

/// <summary>The lists of the wanted license plates and persons in the database of Kalmar, when it is on the SQL Server of LiveView. They are only read.</summary>
public static class KalmarDatabase
{
    private const string DatabaseName = "Kalmar";

    /// <summary>The plates (as police.hu writes them) and the time of their last update (UTC); null when there is no such list.</summary>
    public static (IReadOnlyCollection<string> LicensePlates, DateTime UpdatedAt)? ReadWantedLicensePlates()
    {
        return Read<(IReadOnlyCollection<string>, DateTime)?>(connection =>
        {
            var updatedAt = connection.QuerySingle<DateTime?>("SELECT MAX(LastSeenAt) FROM WantedVehiclePlates");
            return updatedAt == null
                ? null
                : (connection.Query<string>("SELECT OriginalPlate FROM WantedVehiclePlates").ToList(), DateTime.SpecifyKind(updatedAt.Value, DateTimeKind.Utc));
        });
    }

    /// <summary>The wanted persons in the order of their names, empty when the list has not been downloaded in Kalmar yet; null when there is no such list.</summary>
    public static IReadOnlyList<WantedPerson> ReadWantedPersons()
    {
        return Read(connection => connection.Query<WantedPerson>("SELECT KoralRecordId, Name, CrimeDescription, ImageUrl, LastSeenAt FROM WantedPersons ORDER BY Name").ToList());
    }

    /// <summary>Null when there is no Kalmar on this server, or the user of LiveView may not read it.</summary>
    private static T Read<T>(Func<SqlConnection, T> read)
    {
        if (DatabaseInitializer.IsInMemoryStorage || String.IsNullOrEmpty(DatabaseInitializer.ConnectionString))
        {
            return default;
        }

        try
        {
            var connectionString = new SqlConnectionStringBuilder(DatabaseInitializer.ConnectionString) { InitialCatalog = DatabaseName }.ConnectionString;
            using (var connection = new SqlConnection(connectionString))
            {
                return read(connection);
            }
        }
        catch (SqlException)
        {
            return default;
        }
    }
}
