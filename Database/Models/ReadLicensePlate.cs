using Database.Enums;
using System;

namespace Database.Models;

/// <summary>A license plate that was seen by a camera, and is kept with its picture: a wanted one, or one of a <see cref="SpeedViolation"/>.</summary>
public class ReadLicensePlate : Mtf.Database.Interfaces.IHasIdentifier<int>
{
    public int Id { get; set; }

    /// <summary>UTC.</summary>
    public DateTime ReadDate { get; set; }

    public string LicensePlate { get; set; }

    public int CameraId { get; set; }

    /// <summary>The picture is a row of SavedImages. It is made and deleted together with this one.</summary>
    public int ImageId { get; set; }

    /// <summary>Percent.</summary>
    public int Confidence { get; set; }

    public LicensePlateStatus Status { get; set; }

    /// <summary>The whole picture (JPEG). It is null in a list, only <c>Select</c> reads it.</summary>
    public byte[] Image { get; set; }
}
