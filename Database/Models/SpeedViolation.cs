using System;

namespace Database.Models;

/// <summary>A car that was faster on a <see cref="RoadSection"/> than allowed: the two read license plates (with their pictures), and the section as it was then.</summary>
public class SpeedViolation : Mtf.Database.Interfaces.IHasIdentifier<int>
{
    public int Id { get; set; }

    public int FirstReadLicensePlateId { get; set; }

    public int SecondReadLicensePlateId { get; set; }

    public int DistanceInMeters { get; set; }

    /// <summary>km/h.</summary>
    public int SpeedLimit { get; set; }

    /// <summary>From here they are the data of the two read license plates.</summary>
    public string LicensePlate { get; set; }

    public int FirstCameraId { get; set; }

    public int SecondCameraId { get; set; }

    /// <summary>UTC.</summary>
    public DateTime FirstReadDate { get; set; }

    /// <summary>UTC.</summary>
    public DateTime SecondReadDate { get; set; }

    /// <summary>km/h.</summary>
    public double AverageSpeed => GetAverageSpeed(DistanceInMeters, SecondReadDate - FirstReadDate);

    /// <summary>km/h.</summary>
    public static double GetAverageSpeed(int distanceInMeters, TimeSpan time)
    {
        return distanceInMeters / 1000.0 / time.TotalHours;
    }
}
