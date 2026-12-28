using Database.Interfaces;
using Database.Models;
using Mtf.Database;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Database.Repositories;

public sealed class SeenLicensePlateRepository : BaseRepository<SeenLicensePlate, int>, ISeenLicensePlateRepository
{
    public SeenLicensePlateRepository() : base(Database.Services.DatabaseInitializer.ConnectionString) { /* no-op */ }

    public ReadOnlyCollection<SeenLicensePlate> Find(string licensePlatePart, IEnumerable<int> cameraIds, int maxRows)
    {
        return Query("SeenLicensePlate.FindSeenLicensePlates", new { LicensePlatePart = licensePlatePart ?? String.Empty, CameraIds = cameraIds, MaxRows = maxRows });
    }

    public void DeleteBefore(DateTime utc)
    {
        Execute("SeenLicensePlate.DeleteSeenLicensePlatesBefore", new { Before = utc });
    }

    public void DeleteAll()
    {
        Execute("SeenLicensePlate.DeleteAllSeenLicensePlates");
    }
}
