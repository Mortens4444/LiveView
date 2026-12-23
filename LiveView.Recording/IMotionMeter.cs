namespace LiveView.Recording
{
    /// <summary>Measures how much a camera image changed compared to the previous one.</summary>
    public interface IMotionMeter
    {
        /// <summary>
        /// Returns the changed area (0-100 percent) compared to the previous image, 0 for the first image,
        /// or null when the image cannot be decoded (it is skipped then).
        /// </summary>
        double? Measure(byte[] jpeg);

        /// <summary>Forgets the previous image, e.g. after a reconnect, so a stale picture does not count as motion.</summary>
        void Reset();

        /// <summary>Where the picture changed at the last <see cref="Measure"/> (for the <see cref="PresetTracker"/>).</summary>
        MotionRegion LastRegion => MotionRegion.None;
    }
}
