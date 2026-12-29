using LiveView.Core.Services.Depth;
using NUnit.Framework;
using OpenCvSharp;
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace LiveView.Depth.Tests
{
    [TestFixture]
    public class DepthCalculatorTests
    {
        private const double MaxError = 0.05;

        private static readonly Size Landscape = new Size(1280, 960);
        private static readonly Size Portrait = new Size(960, 1280);
        private static readonly double[] Middle = { 0, 0, 0 };
        private static readonly double[] Straight = { 0, 0, 0 };

        private DepthCalculator calculator;
        private Scene scene;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            calculator = new DepthCalculator();
            scene = new Scene();
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            calculator.Dispose();
            scene.Dispose();
        }

        [TestCase(0.12, 0, 0, 0, 0, 0, TestName = "The second camera is on the right")]
        [TestCase(-0.12, 0, 0, 0, 0, 0, TestName = "The second camera is on the left")]
        [TestCase(0, -0.12, 0, 0, 0, 0, TestName = "The second camera is above")]
        [TestCase(0, 0.12, 0, 0, 0, 0, TestName = "The second camera is below")]
        [TestCase(0.2, 0.03, 0.02, 2, -5, 3, TestName = "The second camera is turned inwards and is askew")]
        [TestCase(-0.3, 0.02, -0.03, -1, 9, -8, TestName = "The second camera is farther and is turned more")]
        public void TwoCamerasMeasureTheDistances(double right, double down, double forward, double pitch, double yaw, double roll)
        {
            var position = new[] { right, down, forward };
            var result = calculator.Calculate(CreateRequest(position, new[] { pitch, yaw, roll }, Landscape, 69, Landscape, 69));

            AssertDistances(result);
        }

        [Test]
        public void DifferentCamerasMeasureTheDistancesToo()
        {
            var result = calculator.Calculate(CreateRequest(new[] { 0.15, 0.01, 0.01 }, new[] { 1.0, -4, 2 }, Portrait, 69, new Size(640, 480), 60));

            AssertDistances(result);
            Assert.That(result.Height, Is.GreaterThan(result.Width));
        }

        [Test]
        public void ZoomedCamerasMeasureTheDistancesToo()
        {
            var result = calculator.Calculate(CreateRequest(new[] { 0.15, -0.01, 0.01 }, new[] { 0.5, -3, 1 }, Landscape, 40, Landscape, 40));

            AssertDistances(result);
        }

        [Test]
        public void AMovedCameraIsNoticed()
        {
            Assert.That(calculator.Calculate(CreateRequest(new[] { 0.12, 0.0, 0 }, Straight, Landscape, 69, Landscape, 69)).Error, Is.Null);

            var request = CreateRequest(new[] { 0.0, 0.12, 0 }, Straight, Landscape, 69, Landscape, 69);
            request.Align = false;
            AssertDistances(calculator.Calculate(request));

            var second = request.SecondPicture;
            request.SecondPicture = CreateGreyPicture();
            Assert.That(calculator.Calculate(request).Error, Does.StartWith("The two cameras see too few common things"));
            request.SecondPicture = second;
            AssertDistances(calculator.Calculate(request));
        }

        [Test]
        public void TheDistanceOfTheCamerasGivesTheScale()
        {
            var request = CreateRequest(new[] { 0.12, 0.0, 0 }, Straight, Landscape, 69, Landscape, 69);
            request.Distance *= 2;

            Assert.That(GetDistance(calculator.Calculate(request), 0, 0), Is.EqualTo(2 * Scene.BoardDistance).Within(2 * MaxError * Scene.BoardDistance));
        }

        [Test]
        public void CamerasAtTheSamePlaceCannotMeasure()
        {
            var result = calculator.Calculate(CreateRequest(Middle, new[] { 0.0, 3, 0 }, Landscape, 69, Landscape, 69));

            Assert.That(result.Error, Is.Not.Null);
            Assert.That(result.Depths, Is.Null);
        }

        [Test]
        public void OnePictureTellsWhatIsNearer()
        {
            var result = calculator.Calculate(new DepthRequest { Picture = scene.TakePicture(Landscape, 69, Middle, Straight), Angle = 69 });

            Assert.That(result.Error, Is.Null);
            Assert.That(result.IsMeasured, Is.False);
            Assert.That(GetDistance(result, 0, 0), Is.LessThan(GetDistance(result, 0.45, 0.2)));
        }

        [Test]
        public void ADamagedPictureIsAnError()
        {
            var result = calculator.Calculate(new DepthRequest { Picture = new byte[] { 1, 2, 3 }, Angle = 69 });

            Assert.That(result.Error, Is.EqualTo("The picture cannot be read."));
        }

        [Test]
        public void TheMessagesAreReadAsTheyWereWritten()
        {
            using (var stream = new MemoryStream())
            {
                new DepthRequest { Picture = new byte[] { 1, 2 }, Angle = 60.5, SecondAngle = 70, Distance = 0.25, Align = true }.Write(stream);
                new DepthResult { Width = 2, Height = 1, FocalLength = 3.5, CenterX = 1, CenterY = 0.5, IsMeasured = true, Picture = new byte[] { 5 }, Depths = new byte[8] }.Write(stream);
                stream.Position = 0;

                var request = DepthRequest.Read(stream);
                Assert.That(request.Picture, Is.EqualTo(new byte[] { 1, 2 }));
                Assert.That(request.SecondPicture, Is.Null);
                Assert.That((request.Angle, request.SecondAngle, request.Distance, request.Align), Is.EqualTo((60.5, 70.0, 0.25, true)));
                var result = DepthResult.Read(stream);
                Assert.That((result.Error, result.Width, result.Height, result.FocalLength, result.CenterX, result.CenterY, result.IsMeasured), Is.EqualTo(((string)null, 2, 1, 3.5, 1.0, 0.5, true)));
                Assert.That(result.Depths, Has.Length.EqualTo(8));
                Assert.That(DepthRequest.Read(stream), Is.Null);
            }
        }

        private DepthRequest CreateRequest(double[] position, double[] turn, Size size, double angle, Size secondSize, double secondAngle)
        {
            return new DepthRequest
            {
                Picture = scene.TakePicture(size, angle, Middle, Straight),
                SecondPicture = scene.TakePicture(secondSize, secondAngle, position, turn),
                Angle = angle,
                SecondAngle = secondAngle,
                Distance = Math.Sqrt(position.Sum(value => value * value)),
                Align = true
            };
        }

        private static byte[] CreateGreyPicture()
        {
            using (var picture = new Mat(Landscape, MatType.CV_8UC3, Scalar.Gray))
            {
                Cv2.ImEncode(".png", picture, out var content);
                return content;
            }
        }

        private static void AssertDistances(DepthResult result)
        {
            Assert.That(result.Error, Is.Null);
            Assert.That(result.IsMeasured, Is.True);
            var measured = MemoryMarshal.Cast<byte, float>(result.Depths).ToArray().Count(depth => depth > 0);
            TestContext.Out.WriteLine($"{result.Width}x{result.Height}, {100 * measured / (result.Width * result.Height)}% measured, {GetDistance(result, 0, 0):0.000} {GetDistance(result, 0.4, 0.1):0.000} {GetDistance(result, -0.35, -0.3):0.000}");
            Assert.That(measured, Is.GreaterThan(result.Width * result.Height / 2));

            // The turned camera looks a little sideways, so the distance along its axis is not the one along the axis of the first camera.
            Assert.That(GetDistance(result, 0, 0), Is.EqualTo(Scene.BoardDistance).Within(MaxError * Scene.BoardDistance));
            Assert.That((GetDistance(result, 0.4, 0.1) + GetDistance(result, -0.4, -0.1)) / 2, Is.EqualTo(Scene.WallDistance).Within(MaxError * Scene.WallDistance));
        }

        /// <summary>The distance at a place of the picture, from its middle (-0.5 - 0.5).</summary>
        private static double GetDistance(DepthResult result, double x, double y)
        {
            var depths = MemoryMarshal.Cast<byte, float>(result.Depths);
            return Math.Abs(depths[(int)((0.5 + y) * result.Height) * result.Width + (int)((0.5 + x) * result.Width)]);
        }
    }
}
