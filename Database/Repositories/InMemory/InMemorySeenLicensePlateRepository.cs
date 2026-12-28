using Database.Interfaces;
using Database.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Database.Repositories.InMemory;

public sealed class InMemorySeenLicensePlateRepository : InMemoryRepository<SeenLicensePlate, int>, ISeenLicensePlateRepository
{
    public ReadOnlyCollection<SeenLicensePlate> Find(string licensePlatePart, IEnumerable<int> cameraIds, int maxRows)
    {
        var ids = cameraIds.ToHashSet();
        lock (SyncRoot)
        {
            return Copy(Items.Where(plate => ids.Contains(plate.CameraId) && plate.LicensePlate.Contains(licensePlatePart ?? String.Empty, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(plate => plate.SeenDate).ThenByDescending(plate => plate.Id).Take(maxRows));
        }
    }

    public void DeleteBefore(DateTime utc)
    {
        lock (SyncRoot)
        {
            RemoveRange(Items.Where(plate => plate.SeenDate < utc).ToList());
        }
    }

    public void DeleteAll()
    {
        lock (SyncRoot)
        {
            RemoveRange(Items.ToList());
        }
    }
}
