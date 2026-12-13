using Database.Models;
using LiveView.Core.Services.MotionRecording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CameraForms.Tests.Services.MotionRecording
{
    [TestFixture]
    public class CameraMotionRecorderTests
    {
        private static readonly DateTime Start = new DateTime(2026, 12, 13, 10, 0, 0);

        private string folder;
        private DateTime now;
        private FakeMotionMeter motionMeter;
        private CameraMotionRecorder recorder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "LiveViewMotionRecorderTests", Guid.NewGuid().ToString("N"));
            now = Start;
            motionMeter = new FakeMotionMeter();
            recorder = CreateRecorder(new MotionRecordingOptions
            {
                Folder = folder,
                ImagesPerSecond = 2,
                ImagesBeforeMotion = 2,
                ImagesAfterMotion = 1,
                MinimumChangedPercent = 1.5
            });
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void NothingIsSavedWithoutMotion()
        {
            Feed(0, 0.5, 1, 1.5, 0);

            Assert.That(SavedImages(), Is.Empty);
        }

        [Test]
        public void MotionSavesTheImagesBeforeItTheMotionImagesAndTheImagesAfterIt()
        {
            // 5 images without motion (only the last 2 are kept), 2 with motion, then 3 without (1 is saved after the motion).
            Feed(0, 0, 0, 0, 0, 20, 30, 0, 0, 0);

            Assert.That(SavedImages(), Is.EqualTo(new[]
            {
                "10-00-01.500.jpg", "10-00-02.000.jpg",
                "10-00-02.500.jpg", "10-00-03.000.jpg",
                "10-00-03.500.jpg"
            }));
        }

        [Test]
        public void ImagesBetweenTheSampledOnesAreSkipped()
        {
            // 2 images per second: the frames 0.1 s apart are only measured every 0.5 s.
            for (var i = 0; i < 10; i++)
            {
                motionMeter.Values.Enqueue(50);
                recorder.ProcessFrame(new[] { (byte)i });
                now = now.AddSeconds(0.1);
            }

            Assert.That(motionMeter.MeasuredImages, Is.EqualTo(2));
            Assert.That(SavedImages(), Is.EqualTo(new[] { "10-00-00.000.jpg", "10-00-00.500.jpg" }));
        }

        [Test]
        public void ImagesThatCannotBeDecodedAreSkipped()
        {
            motionMeter.Values.Enqueue(null);
            recorder.ProcessFrame(new byte[] { 1 });
            now = now.AddSeconds(0.5);
            Feed(20);

            Assert.That(SavedImages(), Is.EqualTo(new[] { "10-00-00.500.jpg" }));
        }

        [Test]
        public void SavedFileContainsTheImageAsItArrived()
        {
            var jpeg = new byte[] { 0xFF, 0xD8, 1, 2, 3, 0xFF, 0xD9 };
            motionMeter.Values.Enqueue(99);

            recorder.ProcessFrame(jpeg);

            var file = Path.Combine(recorder.CameraFolder, "2026-12-13", "10-00-00.000.jpg");
            Assert.That(File.ReadAllBytes(file), Is.EqualTo(jpeg));
        }

        [TestCase("Kamera", 1, "Kamera")]
        [TestCase("Front: door?", 2, "Front_ door_")]
        [TestCase("  ", 3, "Camera 3")]
        public void CameraFolderNameIsAValidFolderName(string cameraName, int cameraId, string expected)
        {
            Assert.That(CameraMotionRecorder.GetFolderName(new Camera { Id = cameraId, CameraName = cameraName }), Is.EqualTo(expected));
        }

        [Test]
        public void TheFolderOfTheCameraIsUsedInsteadOfTheDefaultFolder()
        {
            var cameraFolder = Path.Combine(folder, "own");
            var camera = new Camera { Id = 1, CameraName = "Kamera", MotionRecordingFolder = cameraFolder + "  " };
            var ownRecorder = new CameraMotionRecorder(camera, new MotionRecordingOptions { Folder = folder }, motionMeter, NullLogger.Instance, () => now);

            Assert.That(ownRecorder.RootFolder, Is.EqualTo(cameraFolder));
            Assert.That(ownRecorder.CameraFolder, Is.EqualTo(Path.Combine(cameraFolder, "Kamera")));
        }

        [TestCase(null)]
        [TestCase("  ")]
        public void WithoutAFolderOfTheCameraTheDefaultFolderIsUsed(string cameraFolder)
        {
            var options = new MotionRecordingOptions { Folder = folder };

            Assert.That(options.GetFolder(new Camera { MotionRecordingFolder = cameraFolder }), Is.EqualTo(folder));
        }

        private CameraMotionRecorder CreateRecorder(MotionRecordingOptions options)
        {
            return new CameraMotionRecorder(new Camera { Id = 1, CameraName = "Kamera" }, options, motionMeter, NullLogger.Instance, () => now);
        }

        private void Feed(params double[] changedPercents)
        {
            foreach (var changedPercent in changedPercents)
            {
                motionMeter.Values.Enqueue(changedPercent);
                recorder.ProcessFrame(new byte[] { 0xFF, 0xD8, (byte)changedPercent, 0xFF, 0xD9 });
                now = now.AddSeconds(0.5);
            }
        }

        private IEnumerable<string> SavedImages()
        {
            var dayFolder = Path.Combine(folder, "Kamera", "2026-12-13");
            return Directory.Exists(dayFolder) ? Directory.GetFiles(dayFolder).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToList() : new List<string>();
        }

        private sealed class FakeMotionMeter : IMotionMeter
        {
            public Queue<double?> Values { get; } = new Queue<double?>();

            public int MeasuredImages { get; private set; }

            public double? Measure(byte[] jpeg)
            {
                MeasuredImages++;
                return Values.Dequeue();
            }

            public void Reset()
            {
            }
        }
    }
}
