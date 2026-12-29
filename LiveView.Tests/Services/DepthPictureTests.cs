using LiveView.Core.Services.Depth;
using LiveView.Dto;
using LiveView.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class DepthPictureTests
    {
        [Test]
        public void TheSettingsOfTheCamerasAreRemembered()
        {
            var settings = new DepthCameraSettings { CameraId = 12, SecondCameraId = 5 };
            settings.SetAngle(12, 60.5);
            settings.SetDistance(12, 5, 7.25);

            var restored = DepthCameraSettings.Parse(settings.ToString());

            Assert.That((restored.CameraId, restored.SecondCameraId), Is.EqualTo((12, 5)));
            Assert.That(restored.GetAngle(12), Is.EqualTo(60.5));
            Assert.That(restored.GetAngle(5), Is.EqualTo(DepthCameraSettings.DefaultAngle));
            Assert.That(restored.GetDistance(5, 12), Is.EqualTo(7.25), "The order of the cameras does not matter.");
            Assert.That(restored.GetDistance(5, 13), Is.EqualTo(DepthCameraSettings.DefaultDistance));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("abc;5=x;=;7")]
        public void DamagedSettingsAreLeftOut(string text)
        {
            var settings = DepthCameraSettings.Parse(text);

            Assert.That((settings.CameraId, settings.SecondCameraId), Is.EqualTo((0, 0)));
            Assert.That(settings.GetAngle(5), Is.EqualTo(DepthCameraSettings.DefaultAngle));
        }

        [Test]
        public void OnlyTheLatestSettingsAreKeptWhenThereAreTooMany()
        {
            var settings = new DepthCameraSettings { CameraId = 100 };
            foreach (var cameraId in Enumerable.Range(100, 200))
            {
                settings.SetAngle(cameraId, 50.5);
            }

            // It was used again.
            settings.SetAngle(100, 51.5);
            var text = settings.ToString();
            var restored = DepthCameraSettings.Parse(text);

            Assert.That(text, Has.Length.LessThanOrEqualTo(256), "The size of the column in the database.");
            Assert.That(restored.CameraId, Is.EqualTo(100));
            Assert.That(restored.GetAngle(100), Is.EqualTo(51.5));
            Assert.That(restored.GetAngle(299), Is.EqualTo(50.5));
            Assert.That(restored.GetAngle(101), Is.EqualTo(DepthCameraSettings.DefaultAngle));
        }

        [TestCase("LiveView.Depth.Missing.exe")]
        [TestCase("where.exe", TestName = "A program that stops at once is an error")]
        public void AProgramThatDoesNotAnswerIsAnError(string fileName)
        {
            using (var process = new DepthProcess(NullLogger.Instance, Path.Combine(Environment.SystemDirectory, fileName)))
            {
                // It is started again for the second picture.
                for (var i = 0; i < 2; i++)
                {
                    Assert.That(async () => await process.CalculateAsync(new DepthRequest { Picture = new byte[100000] }), Throws.InstanceOf<IOException>());
                }
            }
        }

        [Test]
        public void NothingIsStartedAfterDispose()
        {
            var process = new DepthProcess(NullLogger.Instance);
            process.Dispose();

            Assert.That(async () => await process.CalculateAsync(new DepthRequest { Picture = Array.Empty<byte>() }), Throws.InstanceOf<ObjectDisposedException>());
        }
    }
}
