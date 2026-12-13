using LiveView.Core.Services.MotionRecording;
using Mtf.Controls.Video;
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace LiveView.Services.MotionRecording
{
    /// <summary>The motion recording measures the change of the images with the motion detector of Mtf.Controls.Video (the one MortoGraphy uses).</summary>
    public sealed class MtfMotionMeter : IMotionMeter
    {
        private readonly MotionDetector motionDetector;

        public MtfMotionMeter(MotionRecordingOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            motionDetector = new MotionDetector
            {
                NoiseThreshold = options.NoiseThreshold,
                CompensateBrightness = options.CompensateBrightness
            };
        }

        public double? Measure(byte[] jpeg)
        {
            if (jpeg == null || jpeg.Length == 0)
            {
                return null;
            }

            try
            {
                using (var stream = new MemoryStream(jpeg, false))
                using (var image = Image.FromStream(stream))
                {
                    return motionDetector.Measure(image);
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is ExternalException || ex is OutOfMemoryException)
            {
                // GDI+ reports a broken (e.g. truncated) JPEG with one of these; the image is skipped.
                return null;
            }
        }

        public void Reset()
        {
            motionDetector.Reset();
        }
    }
}
