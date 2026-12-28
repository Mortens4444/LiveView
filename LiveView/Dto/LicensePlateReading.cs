using System.Drawing;

namespace LiveView.Dto
{
    /// <summary>A license plate on a picture.</summary>
    public sealed class LicensePlateReading
    {
        /// <summary>Only capital letters and digits, without spaces and hyphens.</summary>
        public string LicensePlate { get; set; }

        /// <summary>0-1: how sure the least certain character is.</summary>
        public float Confidence { get; set; }

        /// <summary>The place of the plate on the picture.</summary>
        public Rectangle Bounds { get; set; }

        /// <summary>At the edge of the picture a part of the plate may be missing.</summary>
        public bool IsAtEdge { get; set; }
    }
}
