using LiveView.Core.Services.MotionRecording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.IO;

namespace CameraForms.Tests.Services.MotionRecording
{
    [TestFixture]
    public class RecorderLocatorTests
    {
        private string file;

        [SetUp]
        public void SetUp()
        {
            file = Path.Combine(Path.GetTempPath(), "LiveViewRecorderLocatorTests", Guid.NewGuid().ToString("N"), "registration.json");
        }

        [TearDown]
        public void TearDown()
        {
            var folder = Path.GetDirectoryName(file);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void ARecorderOfThisComputerPublishedInTheFileIsFoundThroughLocalhost()
        {
            new RecorderRegistration(null, NullLogger.Instance, file).Publish(new RecorderEndpoint
            {
                MachineName = Environment.MachineName,
                Address = "recorder.example",
                Port = 4445,
                CertificateHash = "ABCDEF",
                AccessKey = "secret"
            });

            var found = new RecorderLocator(null, file).Find();

            Assert.That(found, Is.Not.Null);
            Assert.That(found.BaseUrl, Is.EqualTo("https://localhost:4445/"));
            Assert.That(found.CertificateHash, Is.EqualTo("ABCDEF"));
            Assert.That(found.AccessKey, Is.EqualTo("secret"));
        }

        [Test]
        public void ARecorderOfAnotherComputerIsReachedAtItsAddress()
        {
            new RecorderRegistration(null, NullLogger.Instance, file).Publish(new RecorderEndpoint
            {
                MachineName = "OTHER-COMPUTER",
                Address = "recorder.example",
                Port = 4445,
                CertificateHash = "ABCDEF",
                AccessKey = "secret"
            });

            Assert.That(new RecorderLocator(null, file).Find().BaseUrl, Is.EqualTo("https://recorder.example:4445/"));
        }

        [Test]
        public void WithoutARegistrationThereIsNoRecorderAndNoStreamSource()
        {
            var locator = new RecorderLocator(null, file);

            Assert.That(locator.Find(), Is.Null);
            Assert.That(locator.GetStreamSource(new Database.Models.Camera { Id = 1, StreamUrl = "http://192.0.2.1/video.cgi" }), Is.Null);
        }

        [Test]
        public void TheStreamOfAnMjpegCameraComesFromTheRecorderOthersDoNot()
        {
            new RecorderRegistration(null, NullLogger.Instance, file).Publish(new RecorderEndpoint
            {
                MachineName = "OTHER-COMPUTER",
                Address = "recorder.example",
                Port = 4445,
                CertificateHash = "ABCDEF",
                AccessKey = "secret"
            });
            var locator = new RecorderLocator(null, file);

            var source = locator.GetStreamSource(new Database.Models.Camera { Id = 7, StreamUrl = "http://192.0.2.1/video.cgi" });

            Assert.That(source.Url, Is.EqualTo("https://recorder.example:4445/camera/7"));
            Assert.That(source.Username, Is.EqualTo(CameraStreamServer.UserName));
            Assert.That(source.Password, Is.EqualTo("secret"));
            Assert.That(source.CertificateHash, Is.EqualTo("ABCDEF"));
            Assert.That(locator.GetStreamSource(new Database.Models.Camera { Id = 8, StreamUrl = "rtsp://192.0.2.1/stream" }), Is.Null, "not an MJPEG stream");
        }
    }
}
