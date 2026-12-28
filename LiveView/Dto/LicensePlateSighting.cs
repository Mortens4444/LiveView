using Database.Enums;
using System;

namespace LiveView.Dto
{
    /// <summary>A license plate that a camera has seen.</summary>
    public sealed class LicensePlateSighting
    {
        /// <summary>The id in the database; null when it is only in the memory (a plate is stored when it is wanted, or was too fast on a road section).</summary>
        public int? Id { get; set; }

        /// <summary>When the picture arrived on which it was read first.</summary>
        public DateTime TimeUtc { get; set; }

        public int CameraId { get; set; }

        public string LicensePlate { get; set; }

        /// <summary>Percent.</summary>
        public int Confidence { get; set; }

        public LicensePlateStatus Status { get; set; }

        /// <summary>It is in the table of all plates (SeenLicensePlates).</summary>
        public bool IsLogged { get; set; }

        /// <summary>The whole picture (JPEG); null for a stored one, it is read from the database when it is shown.</summary>
        public byte[] Picture { get; set; }
    }
}
