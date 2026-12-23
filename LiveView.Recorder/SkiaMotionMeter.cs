using LiveView.Recording;
using SkiaSharp;
using System;

namespace LiveView.Recorder
{
    /// <summary>
    /// Decodes the JPEG image with SkiaSharp (on every platform), scales it to the thumbnail of the <see cref="MotionDetector"/> and measures its change.
    /// The JPEG is decoded at a reduced size when it is much bigger (the decoder averages the 8x8 blocks), then scaled with mipmaps: both average the pixels,
    /// like the high quality scaling of the Windows version, so the sensor noise does not count as motion.
    /// </summary>
    public sealed class SkiaMotionMeter : IMotionMeter
    {
        private static readonly SKSamplingOptions Sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear);

        private readonly MotionDetector motionDetector;

        public SkiaMotionMeter(MotionRecordingOptions options)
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
            var luma = GetThumbnailLuma(jpeg);
            return luma == null ? (double?)null : motionDetector.Measure(luma);
        }

        public void Reset()
        {
            motionDetector.Reset();
        }

        public MotionRegion LastRegion => motionDetector.LastRegion;

        /// <summary>The brightness of the <see cref="MotionDetector.SampleWidth"/> x <see cref="MotionDetector.SampleHeight"/> thumbnail, or null when the image cannot be decoded.</summary>
        public static byte[] GetThumbnailLuma(byte[] jpeg)
        {
            if (jpeg == null || jpeg.Length == 0)
            {
                return null;
            }

            using (var data = SKData.CreateCopy(jpeg))
            using (var codec = SKCodec.Create(data))
            {
                if (codec == null)
                {
                    return null;
                }

                // The smallest size the decoder can give that is still at least twice the thumbnail.
                var scale = Math.Min(1f, Math.Max(2f * MotionDetector.SampleWidth / codec.Info.Width, 2f * MotionDetector.SampleHeight / codec.Info.Height));
                var size = codec.GetScaledDimensions(scale);
                var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
                using (var decoded = new SKBitmap(info))
                {
                    var result = codec.GetPixels(info, decoded.GetPixels());
                    // A truncated image still gives its decoded part; anything else is skipped.
                    if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
                    {
                        return null;
                    }

                    using (var image = SKImage.FromBitmap(decoded))
                    using (var thumbnail = new SKBitmap(new SKImageInfo(MotionDetector.SampleWidth, MotionDetector.SampleHeight, SKColorType.Rgba8888, SKAlphaType.Premul)))
                    using (var canvas = new SKCanvas(thumbnail))
                    {
                        canvas.DrawImage(image, new SKRect(0, 0, MotionDetector.SampleWidth, MotionDetector.SampleHeight), Sampling);
                        canvas.Flush();
                        var pixels = thumbnail.GetPixelSpan();
                        var luma = new byte[MotionDetector.SampleLength];
                        for (var i = 0; i < luma.Length; i++)
                        {
                            var pixel = i * 4;
                            luma[i] = MotionDetector.Luma(pixels[pixel], pixels[pixel + 1], pixels[pixel + 2]);
                        }

                        return luma;
                    }
                }
            }
        }
    }
}
