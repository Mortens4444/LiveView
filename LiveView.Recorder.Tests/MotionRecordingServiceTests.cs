using LiveView.Recording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class MotionRecordingServiceTests
    {
        private MotionRecordingService service;

        [SetUp]
        public void SetUp()
        {
            service = new MotionRecordingService(options => new NoMotionMeter(), NullLogger.Instance);
        }

        [TearDown]
        public void TearDown()
        {
            service.Dispose();
        }

        [Test]
        public void OnlyTheRecordedCamerasWithAKnownStreamAndAFolderAreRead()
        {
            service.Start(Settings(
                Camera(1, record: true),
                Camera(2, record: false),
                Camera(3, record: true, url: "mms://192.0.2.3/stream"),
                Camera(4, record: true, folder: null),
                Camera(5, record: true, url: "rtsp://127.0.0.1:9/stream")));

            Assert.That(service.Streams.Select(reader => reader.Camera.Id), Is.EquivalentTo(new[] { 1, 5 }));
            Assert.That(service.Streams.Select(reader => reader.Recorder), Has.All.Not.Null);
        }

        [Test]
        public void AChangedCameraIsRestartedTheOthersGoOn()
        {
            service.Start(Settings(Camera(1, record: true), Camera(2, record: true)));
            var first = service.Streams.Single(reader => reader.Camera.Id == 1);
            var second = service.Streams.Single(reader => reader.Camera.Id == 2);

            var changes = service.Apply(Settings(Camera(1, record: true), Camera(2, record: true, url: "http://127.0.0.1:9/other")));

            Assert.That(changes, Is.EqualTo(2), "camera 2 stopped and started");
            Assert.That(service.Streams.Single(reader => reader.Camera.Id == 1), Is.SameAs(first));
            Assert.That(service.Streams.Single(reader => reader.Camera.Id == 2), Is.Not.SameAs(second));
        }

        [Test]
        public void TheSameSettingsAgainChangeNothing()
        {
            service.Start(Settings(Camera(1, record: true)));

            Assert.That(service.Apply(Settings(Camera(1, record: true))), Is.Zero);
        }

        [Test]
        public void ARemovedCameraOrARecordingTurnedOffStopsItsStream()
        {
            service.Start(Settings(Camera(1, record: true), Camera(2, record: true)));

            service.Apply(Settings(Camera(2, record: false)));

            Assert.That(service.Streams, Is.Empty);
        }

        [Test]
        public void ChangedCommonSettingsRestartEveryRecordedCamera()
        {
            service.Start(Settings(Camera(1, record: true)));
            var before = service.Streams.Single();
            var changed = Settings(Camera(1, record: true));
            changed.MotionRecording.MinimumChangedPercent = 5;

            service.Apply(changed);

            Assert.That(service.Streams.Single(), Is.Not.SameAs(before));
            Assert.That(service.Options.MinimumChangedPercent, Is.EqualTo(5));
        }

        [Test]
        public void TheStatusListsEveryServedCamera()
        {
            service.Start(Settings(Camera(1, record: true), Camera(2, record: false)));

            var status = System.Text.Json.JsonSerializer.Deserialize<RecorderStatus>(service.GetStatusJson());

            Assert.That(status.Cameras.Select(camera => camera.Id), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(status.Cameras[0].Recorded, Is.True);
            Assert.That(status.Cameras[1].Recorded, Is.False);
            Assert.That(status.Cameras[1].Connected, Is.False, "nobody watches it");
        }

        [Test]
        public void TheExpiredImagesOfACameraThatIsNotRecordedAnyMoreAreDeletedToo()
        {
            var folder = Path.Combine(Path.GetTempPath(), "LiveView.Recorder.Tests", Guid.NewGuid().ToString("N"));
            try
            {
                var recorded = CreateImage(folder, "recorded", daysOld: 100);
                var stopped = CreateImage(folder, "stopped", daysOld: 100);
                var fresh = CreateImage(folder, "stopped", daysOld: 1);
                var unknown = CreateImage(folder, "deleted camera", daysOld: 100);
                var settings = Settings(
                    Camera(1, record: true, folder: Path.Combine(folder, "recorded")),
                    Camera(2, record: false, folder: Path.Combine(folder, "stopped")));
                settings.MotionRecording.RetentionDays = 30;

                service.Start(settings);

                Assert.That(() => File.Exists(recorded) || File.Exists(stopped), Is.False.After(10000, 50));
                Assert.That(File.Exists(fresh), Is.True);
                Assert.That(File.Exists(unknown), Is.True, "not the folder of a known camera");
            }
            finally
            {
                service.Dispose();
                Directory.Delete(folder, true);
            }
        }

        private static string CreateImage(string folder, string camera, int daysOld)
        {
            var time = DateTime.Now.AddDays(-daysOld);
            var dayFolder = Directory.CreateDirectory(Path.Combine(folder, camera, time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            var path = Path.Combine(dayFolder.FullName, "image.jpg");
            File.WriteAllText(path, "image");
            File.SetLastWriteTime(path, time);
            return path;
        }

        private static RecorderSettings Settings(params RecorderCamera[] cameras)
        {
            var settings = new RecorderSettings();
            settings.Cameras.AddRange(cameras);
            settings.Validate();
            return settings;
        }

        /// <summary>Nothing listens on port 9 (discard) of the loopback address: the stream fails at once and is retried, nothing is recorded.</summary>
        private static RecorderCamera Camera(int id, bool record, string url = null, string folder = "unused")
        {
            return new RecorderCamera
            {
                Id = id,
                Name = $"Camera {id}",
                Url = url ?? $"http://127.0.0.1:9/camera{id}",
                Record = record,
                Folder = folder == null ? null : System.IO.Path.Combine(System.IO.Path.GetTempPath(), "LiveViewMotionRecordingServiceTests", folder)
            };
        }

        private sealed class NoMotionMeter : IMotionMeter
        {
            public double? Measure(byte[] jpeg) => 0;

            public void Reset()
            {
            }
        }
    }
}
