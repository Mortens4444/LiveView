using LiveView.Recording;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class MotionRecordingRetentionTests
    {
        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "LiveViewMotionRetentionTests", Guid.NewGuid().ToString("N"));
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
        public void DayFoldersOlderThanTheRetentionAreDeletedTheOthersAreKept()
        {
            CreateImage("Kamera", "2026-12-10", "10-00-00.000.jpg");
            CreateImage("Kamera", "2026-12-10", "10-00-00.500.jpg");
            CreateImage("Kamera", "2026-12-11", "08-00-00.000.jpg");
            CreateImage("Kamera", "2026-12-13", "12-00-00.000.jpg");
            CreateImage("Garage", "2026-12-09", "23-59-59.999.jpg");

            var deleted = MotionRecordingRetention.DeleteExpired(Path.Combine(folder, "Kamera"), 3, new DateTime(2026, 12, 13, 12, 30, 0));

            Assert.That(deleted, Is.EqualTo(2));
            Assert.That(Directory.Exists(Path.Combine(folder, "Kamera", "2026-12-10")), Is.False);
            Assert.That(Directory.Exists(Path.Combine(folder, "Garage", "2026-12-09")), Is.True, "only the folder of the camera is cleaned");
            Assert.That(File.Exists(Path.Combine(folder, "Kamera", "2026-12-11", "08-00-00.000.jpg")), Is.True);
            Assert.That(File.Exists(Path.Combine(folder, "Kamera", "2026-12-13", "12-00-00.000.jpg")), Is.True);
        }

        [Test]
        public void OnlyImagesAreDeletedOtherFilesAndFoldersAreKept()
        {
            CreateImage("Kamera", "2026-12-01", "10-00-00.000.jpg");
            File.WriteAllText(Path.Combine(folder, "Kamera", "2026-12-01", "notes.txt"), "keep");
            Directory.CreateDirectory(Path.Combine(folder, "Kamera", "old stuff"));

            var deleted = MotionRecordingRetention.DeleteExpired(Path.Combine(folder, "Kamera"), 3, new DateTime(2026, 12, 13));

            Assert.That(deleted, Is.EqualTo(1));
            Assert.That(File.Exists(Path.Combine(folder, "Kamera", "2026-12-01", "notes.txt")), Is.True);
            Assert.That(Directory.Exists(Path.Combine(folder, "Kamera", "old stuff")), Is.True);
        }

        [Test]
        public void ExpiredVideosAndUnfinishedVideosAreDeletedToo()
        {
            CreateImage("Kamera", "2026-12-01", "10-00-00.000.avi");
            CreateImage("Kamera", "2026-12-01", "11-00-00.000.avi.part");
            CreateImage("Kamera", "2026-12-13", "10-00-00.000.avi");

            var deleted = MotionRecordingRetention.DeleteExpired(Path.Combine(folder, "Kamera"), 3, new DateTime(2026, 12, 13));

            Assert.That(deleted, Is.EqualTo(2));
            Assert.That(Directory.Exists(Path.Combine(folder, "Kamera", "2026-12-01")), Is.False);
            Assert.That(File.Exists(Path.Combine(folder, "Kamera", "2026-12-13", "10-00-00.000.avi")), Is.True);
        }

        [Test]
        public void AFileInUseDoesNotKeepTheOtherExpiredFiles()
        {
            CreateImage("Kamera", "2026-12-01", "10-00-00.000.avi");
            CreateImage("Kamera", "2026-12-01", "11-00-00.000.avi");
            CreateImage("Kamera", "2026-12-02", "10-00-00.000.jpg");
            var errors = new List<Exception>();

            int deleted;
            var openFile = Path.Combine(folder, "Kamera", "2026-12-01", "10-00-00.000.avi");
            using (new FileStream(openFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                deleted = MotionRecordingRetention.DeleteExpired(Path.Combine(folder, "Kamera"), 3, new DateTime(2026, 12, 13), errors.Add);
            }

            Assert.That(deleted, Is.EqualTo(2));
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(File.Exists(openFile), Is.True);
            Assert.That(Directory.Exists(Path.Combine(folder, "Kamera", "2026-12-02")), Is.False);
        }

        [Test]
        public void MissingFolderIsNotAnError()
        {
            Assert.That(MotionRecordingRetention.DeleteExpired(folder, 3, DateTime.Now), Is.Zero);
        }

        private void CreateImage(string camera, string day, string fileName)
        {
            var dayFolder = Path.Combine(folder, camera, day);
            Directory.CreateDirectory(dayFolder);
            File.WriteAllBytes(Path.Combine(dayFolder, fileName), new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 });
        }
    }
}
