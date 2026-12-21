using System;

namespace LiveView.Recording
{
    /// <summary>
    /// Measures how much an image changed compared to the previous one, on a small grayscale thumbnail of it (the scaling averages out the sensor noise):
    /// the motion value is the percentage of thumbnail pixels whose brightness changed more than <see cref="NoiseThreshold"/>.
    /// The same method as the MotionDetector of Mtf.Controls.Video, without System.Drawing, so it runs on Linux too
    /// (the image is decoded and scaled by the caller, see <see cref="IMotionMeter"/>).
    /// </summary>
    public sealed class MotionDetector
    {
        public const int SampleWidth = 64;
        public const int SampleHeight = 48;
        public const int SampleLength = SampleWidth * SampleHeight;

        private readonly object sync = new object();
        private byte[] previous;

        /// <summary>Brightness difference (0-255) a thumbnail pixel must exceed to count as changed.</summary>
        public int NoiseThreshold { get; set; } = 25;

        /// <summary>
        /// Ignores a change of brightness that affects the whole picture (auto exposure, day/night switch, a light switched on):
        /// the typical brightness difference of the image is subtracted before thresholding.
        /// </summary>
        public bool CompensateBrightness { get; set; } = true;

        /// <summary>
        /// Returns the percentage (0-100) of the picture that changed since the previous image. <paramref name="luma"/> is the brightness of the
        /// <see cref="SampleWidth"/> x <see cref="SampleHeight"/> thumbnail, row by row. The first image has nothing to compare with: 0.
        /// </summary>
        public double Measure(byte[] luma)
        {
            if (luma == null)
            {
                throw new ArgumentNullException(nameof(luma));
            }

            if (luma.Length != SampleLength)
            {
                throw new ArgumentException($"The thumbnail must have {SampleLength} pixels, not {luma.Length}.", nameof(luma));
            }

            byte[] last;
            lock (sync)
            {
                last = previous;
                previous = luma;
            }

            if (last == null)
            {
                return 0;
            }

            var shift = CompensateBrightness ? MedianDifference(luma, last) : 0;
            var changed = 0;
            for (var i = 0; i < luma.Length; i++)
            {
                if (Math.Abs(luma[i] - last[i] - shift) > NoiseThreshold)
                {
                    changed++;
                }
            }

            return changed * 100.0 / luma.Length;
        }

        /// <summary>Forgets the previous image, e.g. after a reconnect, so a stale picture does not count as motion.</summary>
        public void Reset()
        {
            lock (sync)
            {
                previous = null;
            }
        }

        /// <summary>The brightness of a pixel (ITU-R BT.601), as the MotionDetector of Mtf.Controls.Video calculates it.</summary>
        public static byte Luma(byte red, byte green, byte blue)
        {
            return (byte)(((red * 299) + (green * 587) + (blue * 114)) / 1000);
        }

        /// <summary>
        /// The brightness change of the typical pixel. Unlike the mean, the median is not dragged by the moving part of the picture
        /// as long as that part is smaller than half of it.
        /// </summary>
        private static int MedianDifference(byte[] current, byte[] last)
        {
            var histogram = new int[511];
            for (var i = 0; i < current.Length; i++)
            {
                histogram[current[i] - last[i] + 255]++;
            }

            var half = current.Length / 2;
            var count = 0;
            for (var difference = 0; difference < histogram.Length; difference++)
            {
                count += histogram[difference];
                if (count > half)
                {
                    return difference - 255;
                }
            }

            return 0;
        }
    }
}
