using Database.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Database.Interfaces;

public interface ISeenLicensePlateRepository
{
    void Insert(SeenLicensePlate model);

    /// <summary>The newest plates of the cameras, the newest first.</summary>
    /// <param name="licensePlatePart">Only the ones that contain it; null or empty: all of them.</param>
    ReadOnlyCollection<SeenLicensePlate> Find(string licensePlatePart, IEnumerable<int> cameraIds, int maxRows);

    void DeleteBefore(DateTime utc);

    void DeleteAll();
}
