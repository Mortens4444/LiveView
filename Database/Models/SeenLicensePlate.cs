using Database.Enums;
using System;

namespace Database.Models;

/// <summary>
/// A license plate that was seen by a camera, whatever its status is. It is stored only when this is turned on, without a picture, and it is deleted after the set number of days.
/// The ones that have to be kept (wanted, too fast) are in <see cref="ReadLicensePlate"/> too.
/// </summary>
public class SeenLicensePlate : Mtf.Database.Interfaces.IHasIdentifier<int>
{
    public int Id { get; set; }

    /// <summary>UTC.</summary>
    public DateTime SeenDate { get; set; }

    public string LicensePlate { get; set; }

    public int CameraId { get; set; }

    /// <summary>Percent.</summary>
    public int Confidence { get; set; }

    public LicensePlateStatus Status { get; set; }
}
