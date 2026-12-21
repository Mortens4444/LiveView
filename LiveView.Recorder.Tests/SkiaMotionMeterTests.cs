using LiveView.Recording;
using SkiaSharp;
using NUnit.Framework;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class SkiaMotionMeterTests
    {
        private static readonly MotionRecordingOptions Options = new MotionRecordingOptions { NoiseThreshold = 25, CompensateBrightness = true };

        [Test]
        public void TheFirstImageHasNothingToCompareWith()
        {
            var meter = new SkiaMotionMeter(Options);

            Assert.That(meter.Measure(CreateJpeg(100)), Is.Zero);
        }

        [Test]
        public void AnObjectAppearingIsMotionOfItsSize()
        {
            var meter = new SkiaMotionMeter(Options);
            meter.Measure(CreateJpeg(100));

            // A white square of 160 x 120 on the 640 x 480 picture: 6.25 percent.
            var changed = meter.Measure(CreateJpeg(100, new SKRect(100, 100, 260, 220)));

            Assert.That(changed, Is.InRange(4.0, 9.0));
        }

        [Test]
        public void TheSameImageAgainIsNoMotion()
        {
            var meter = new SkiaMotionMeter(Options);
            var jpeg = CreateJpeg(100, new SKRect(100, 100, 260, 220));
            meter.Measure(jpeg);

            Assert.That(meter.Measure(jpeg), Is.Zero);
        }

        [Test]
        public void ALightSwitchedOnIsNoMotionWithBrightnessCompensation()
        {
            var meter = new SkiaMotionMeter(Options);
            meter.Measure(CreateJpeg(80));

            Assert.That(meter.Measure(CreateJpeg(160)), Is.Zero);
        }

        [Test]
        public void AfterResetTheNextImageIsNotCompared()
        {
            var meter = new SkiaMotionMeter(Options);
            meter.Measure(CreateJpeg(100));
            meter.Reset();

            Assert.That(meter.Measure(CreateJpeg(100, new SKRect(0, 0, 640, 240))), Is.Zero);
        }

        [Test]
        public void AnImageThatIsNotAJpegIsSkipped()
        {
            var meter = new SkiaMotionMeter(Options);

            Assert.That(meter.Measure(new byte[] { 1, 2, 3, 4 }), Is.Null);
            Assert.That(meter.Measure(new byte[0]), Is.Null);
            Assert.That(meter.Measure(null), Is.Null);
        }

        [Test]
        public void TheThumbnailIsTheBrightnessOfThePicture()
        {
            var luma = SkiaMotionMeter.GetThumbnailLuma(CreateJpeg(100));

            Assert.That(luma, Has.Length.EqualTo(MotionDetector.SampleLength));
            Assert.That(luma, Has.All.InRange(95, 105));
        }

        /// <summary>A gray 640 x 480 JPEG, with a white rectangle when <paramref name="whiteArea"/> is given.</summary>
        private static byte[] CreateJpeg(byte gray, SKRect? whiteArea = null)
        {
            using (var bitmap = new SKBitmap(640, 480))
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(new SKColor(gray, gray, gray));
                if (whiteArea.HasValue)
                {
                    using (var paint = new SKPaint { Color = SKColors.White })
                    {
                        canvas.DrawRect(whiteArea.Value, paint);
                    }
                }

                canvas.Flush();
                using (var image = SKImage.FromBitmap(bitmap))
                using (var data = image.Encode(SKEncodedImageFormat.Jpeg, 90))
                {
                    return data.ToArray();
                }
            }
        }
    }
}
