namespace Database.Models;

/// <summary>A piece of a road between two cameras. The average speed of the cars that both cameras have seen is calculated on it, in both directions.</summary>
public class RoadSection : Mtf.Database.Interfaces.IHasIdentifier<int>
{
    public int Id { get; set; }

    public int FirstCameraId { get; set; }

    public int SecondCameraId { get; set; }

    public int DistanceInMeters { get; set; }

    /// <summary>km/h.</summary>
    public int SpeedLimit { get; set; }
}
