using LiveView.Recording;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class RecorderSettingsTests
    {
        private string file;

        [SetUp]
        public void SetUp()
        {
            file = Path.Combine(Path.GetTempPath(), "LiveViewRecorderSettingsTests", Guid.NewGuid().ToString("N"), "recorder.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(Path.GetDirectoryName(file), true);
        }

        [Test]
        public void AHandWrittenFileWithCommentsAndAnyCaseIsRead()
        {
            File.WriteAllText(file, @"{
  // The port of the camera windows.
  ""port"": 4446,
  ""MotionRecording"": { ""Folder"": ""J:\\AI\\Video"", ""ImagesPerSecond"": 4, },
  ""cameras"": [
    { ""Id"": 1, ""Name"": ""Kamera"", ""Url"": ""http://192.168.50.146/videostream.cgi"", ""UserName"": ""admin"", ""Password"": ""secret"", ""Folder"": ""J:\\AI\\Video\\Kamera"" },
    { ""Id"": 2, ""Name"": ""Garage"", ""Url"": ""http://192.0.2.2/mjpg"", ""Record"": false }
  ]
}");

            var settings = RecorderSettings.Load(file);

            Assert.That(settings.Port, Is.EqualTo(4446));
            Assert.That(settings.MotionRecording.Folder, Is.EqualTo(@"J:\AI\Video"));
            Assert.That(settings.MotionRecording.ImagesPerSecond, Is.EqualTo(4));
            Assert.That(settings.MotionRecording.RetentionDays, Is.EqualTo(7), "the missing values keep their defaults");
            Assert.That(settings.MotionRecording.SaveVideo, Is.True, "a video is made by default");
            Assert.That(settings.MotionRecording.SaveImages, Is.False, "only the video by default");
            Assert.That(settings.MotionRecording.VideoSecondsBeforeMotion, Is.EqualTo(1));
            Assert.That(settings.Cameras.Select(camera => camera.Name), Is.EqualTo(new[] { "Kamera", "Garage" }));
            Assert.That(settings.Cameras[0].Record, Is.True, "a camera is recorded unless it says otherwise");
            Assert.That(settings.Cameras[0].Password, Is.EqualTo("secret"));
            Assert.That(settings.Cameras[1].Record, Is.False);
        }

        [Test]
        public void SavedSettingsAreReadBackTheSame()
        {
            var settings = new RecorderSettings
            {
                PublicAddress = "recorder.example",
                MotionRecording = new MotionRecordingOptions { Folder = "/srv/video", MinimumChangedPercent = 2.5 }
            };
            settings.Cameras.Add(new RecorderCamera { Id = 3, Name = "Door", Url = "http://192.0.2.3/video.mjpg", Folder = "/srv/video/door" });

            settings.Save(file);
            var read = RecorderSettings.Load(file);

            Assert.That(read.ToString(), Is.EqualTo(settings.ToString()));
            Assert.That(read.Cameras.Single().Fingerprint, Is.EqualTo(settings.Cameras.Single().Fingerprint));
            Assert.That(File.Exists(file + ".tmp"), Is.False);
            Assert.That(File.ReadAllText(file), Does.Not.Contain("Fingerprint").And.Not.Contain("FolderName"), "only the settings are written, not the calculated values");
        }

        [Test]
        public void ValuesOutOfRangeAreCorrected()
        {
            File.WriteAllText(file, @"{ ""MotionRecording"": { ""RetentionDays"": 0, ""ImagesPerSecond"": 0, ""NoiseThreshold"": 300, ""MinimumChangedPercent"": -1 } }");

            var options = RecorderSettings.Load(file).MotionRecording;

            Assert.That(options.RetentionDays, Is.EqualTo(1));
            Assert.That(options.ImagesPerSecond, Is.EqualTo(0.1));
            Assert.That(options.NoiseThreshold, Is.EqualTo(255));
            Assert.That(options.MinimumChangedPercent, Is.Zero);
        }

        [TestCase(@"{ ""Cameras"": [ { ""Id"": 1 }, { ""Id"": 1 } ] }", "camera id 1")]
        [TestCase(@"{ ""Port"": 70000 }", "Port")]
        [TestCase(@"{ ""Cameras"": [ ", "not valid JSON")]
        [TestCase(@"null", "empty")]
        public void AnInvalidFileIsRejectedWithItsReason(string content, string reason)
        {
            File.WriteAllText(file, content);

            Assert.That(() => RecorderSettings.Load(file), Throws.InstanceOf<InvalidDataException>().With.Message.Contains(reason));
        }
    }
}
