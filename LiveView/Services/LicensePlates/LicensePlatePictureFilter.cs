using LiveView.Recording;
using System;

namespace LiveView.Services.LicensePlates
{
    /// <summary>
    /// Decides on which pictures of a camera the license plates are read. The recognition takes about 0.2 seconds on two threads,
    /// so it runs only while something moves, and not on every picture then: a busy road (or a video played over and over) would keep it running all the time.
    /// </summary>
    public sealed class LicensePlatePictureFilter
    {
        /// <summary>At most two pictures in a second. A plate has to be read twice, and a fast car is in the picture only for a second or two.</summary>
        public static readonly TimeSpan MinTimeBetweenReadings = TimeSpan.FromMilliseconds(500);

        /// <summary>Percent of the picture.</summary>
        private const double MinimumChange = 0.2;

        /// <summary>A car that has stopped is read a few times more. Not a time: the first readings are slow.</summary>
        private const int PicturesAfterChange = 5;

        private readonly MotionDetector motionDetector = new MotionDetector();
        private int picturesToRead = PicturesAfterChange;
        private DateTime? lastReading;

        /// <summary>Call it with every picture, also with the ones that come too early to be read: the motion on them counts, then the next one is read.</summary>
        /// <param name="luma">The brightness of the picture, see <see cref="MotionDetector.Measure"/>.</param>
        /// <param name="timeUtc">When the picture has arrived.</param>
        public bool ShouldRead(byte[] luma, DateTime timeUtc)
        {
            if (motionDetector.Measure(luma) >= MinimumChange)
            {
                picturesToRead = PicturesAfterChange;
            }

            // The time can go backwards when the clock of the computer is set: that must not stop the reading.
            var sinceLastReading = timeUtc - lastReading;
            if (picturesToRead == 0 || (sinceLastReading >= TimeSpan.Zero && sinceLastReading < MinTimeBetweenReadings))
            {
                return false;
            }

            picturesToRead--;
            lastReading = timeUtc;
            return true;
        }
    }
}
