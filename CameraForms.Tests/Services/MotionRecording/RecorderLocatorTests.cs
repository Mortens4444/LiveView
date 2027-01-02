using LiveView.Core.Services.MotionRecording;
using LiveView.Recording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CameraForms.Tests.Services.MotionRecording
{
    [TestFixture]
    [NonParallelizable]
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
        public void TheRecorderOfThisComputerIsFoundThroughLocalhost()
        {
            Register(DateTime.UtcNow);

            var found = new RecorderLocator(null, file).Find();

            Assert.That(found, Is.Not.Null);
            Assert.That(found.BaseUrl, Is.EqualTo("https://localhost:4445/"));
            Assert.That(found.CertificateHash, Is.EqualTo("ABCDEF"));
            Assert.That(found.AccessKey, Is.EqualTo("secret"));
        }

        [Test]
        public void ARecorderThatStoppedWritingItsRegistrationIsNotRunning()
        {
            Register(DateTime.UtcNow - RecorderLocator.AliveWindow - TimeSpan.FromSeconds(1));

            Assert.That(new RecorderLocator(null, file).Find(), Is.Null);
        }

        [Test]
        public void TheConfiguredRecorderOfAnotherComputerIsUsedInsteadOfTheLocalOne()
        {
            Register(DateTime.UtcNow);

            var found = new RecorderLocator(() => "https://liveview:key@nas.example:4446/?sha256=0123", file).Find();

            Assert.That(found.BaseUrl, Is.EqualTo("https://nas.example:4446/"));
            Assert.That(found.AccessKey, Is.EqualTo("key"));
        }

        [Test]
        public void AnInvalidConfiguredUrlMeansNoRecorder()
        {
            Register(DateTime.UtcNow);

            Assert.That(new RecorderLocator(() => "https://nas.example:4446/", file).Find(), Is.Null);
        }

        [Test]
        public void WithoutARecorderThereIsNoStreamSource()
        {
            var locator = new RecorderLocator(null, file);

            Assert.That(locator.Find(), Is.Null);
            Assert.That(locator.GetStreamSource(new Database.Models.Camera { Id = 1, StreamUrl = "http://192.0.2.1/video.cgi" }), Is.Null);
        }

        [Test]
        public void OnlyTheCamerasOfTheRecorderSettingsAreWatchedThroughIt()
        {
            using (var certificate = CreateServerCertificate())
            using (var server = new CameraStreamServer(certificate, "secret", NullLogger.Instance, IPAddress.Loopback))
            {
                server.StatusProvider = () => "{\"MachineName\":\"PC\",\"Cameras\":[{\"Id\":7}]}";
                server.Start();
                var url = new RecorderEndpoint { Address = "127.0.0.1", Port = server.Port, AccessKey = "secret", CertificateHash = server.CertificateHash }.ToConnectionUrl();
                var locator = new RecorderLocator(() => url, file);

                var source = locator.GetStreamSource(new Database.Models.Camera { Id = 7, StreamUrl = "http://192.0.2.1/video.cgi" });

                Assert.That(source, Is.Not.Null);
                Assert.That(source.Url, Is.EqualTo($"https://127.0.0.1:{server.Port}/camera/7"));
                Assert.That(source.Username, Is.EqualTo(CameraStreamServer.UserName));
                Assert.That(source.Password, Is.EqualTo("secret"));
                Assert.That(source.CertificateHash, Is.EqualTo(server.CertificateHash));
                Assert.That(locator.GetStreamSource(new Database.Models.Camera { Id = 7, IpAddress = "192.0.2.1", StreamUrl = "http://{username}:{password}@{ip_address}/video.cgi" }), Is.Not.Null, "with placeholders");
                Assert.That(locator.GetStreamSource(new Database.Models.Camera { Id = 8, StreamUrl = "http://192.0.2.1/video.cgi" }), Is.Null, "not in recorder.json");
                Assert.That(locator.GetStreamSource(new Database.Models.Camera { Id = 7, StreamUrl = "rtsp://192.0.2.1/stream" }), Is.Not.Null, "an RTSP stream");
                Assert.That(locator.GetStreamSource(new Database.Models.Camera { Id = 7, StreamUrl = "mms://192.0.2.1/stream" }), Is.Null, "the recorder cannot read it");
                Assert.That(locator.GetStreamSource(new Database.Models.Camera { Id = 7, StreamUrl = KinectCamera.Url }), Is.Not.Null, "the Kinect of the recorder");
            }
        }

        [Test]
        public void ARecorderThatDoesNotAnswerServesNoCamera()
        {
            // Nothing listens on the discard port of the loopback address.
            var locator = new RecorderLocator(() => "https://liveview:secret@127.0.0.1:9/?sha256=AB", file);

            Assert.That(locator.GetStreamSource(new Database.Models.Camera { Id = 7, StreamUrl = "http://192.0.2.1/video.cgi" }), Is.Null);
        }

        private void Register(DateTime lastSeenUtc)
        {
            RecorderRegistrationFile.Write(new RecorderEndpoint
            {
                MachineName = Environment.MachineName,
                Address = "recorder.example",
                Port = 4445,
                CertificateHash = "ABCDEF",
                AccessKey = "secret",
                LastSeenUtc = lastSeenUtc
            }, file);
        }

        private static X509Certificate2 CreateServerCertificate()
        {
            using (var rsa = RSA.Create(2048))
            {
                var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using (var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)))
                {
                    return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.UserKeySet);
                }
            }
        }
    }
}
