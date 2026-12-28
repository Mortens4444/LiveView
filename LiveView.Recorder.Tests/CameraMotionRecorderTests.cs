using LiveView.Recording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace LiveView.Recorder.Tests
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
                MinimumChangedPercent = 1.5,
                SaveImages = true,
                SaveVideo = false
            });
        }

        [TearDown]
        public void TearDown()
        {
            recorder.Dispose();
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
        public void TheRecordingGoesOnWhenTheClockIsSetBack()
        {
            // The end of the daylight saving time: 10:59:59 is followed by 10:00:00.
            now = Start.AddHours(1);
            Feed(0, 0);
            now = Start;
            Feed(0, 20, 30, 0, 0);

            Assert.That(recorder.MotionCount, Is.EqualTo(1));
            Assert.That(SavedImages(), Is.EqualTo(new[] { "10-00-00.000.jpg", "10-00-00.500.jpg", "10-00-01.000.jpg", "10-00-01.500.jpg" }));
        }

        [Test]
        public void EveryMotionIsCounted()
        {
            Feed(0, 20, 30, 0, 0);
            Assert.That(recorder.MotionCount, Is.EqualTo(1));

            Feed(0, 20);
            Assert.That(recorder.MotionCount, Is.EqualTo(2));
            Assert.That(recorder.Motion, Is.True);
        }

        [Test]
        public void TheImagesOfTheFirstSecondsOfAStreamAreNotMotion()
        {
            recorder.WarmUp = TimeSpan.FromSeconds(1);

            // The camera adjusts its exposure at the start (0 and 0.5 s), then a real motion (1.5 s).
            Feed(40, 40, 0, 20, 0);

            Assert.That(SavedImages(), Is.EqualTo(new[] { "10-00-00.500.jpg", "10-00-01.000.jpg", "10-00-01.500.jpg", "10-00-02.000.jpg" }));
        }

        [Test]
        public void AfterALostStreamTheWarmUpStartsAgain()
        {
            recorder.WarmUp = TimeSpan.FromSeconds(1);
            Feed(0, 0, 0);
            recorder.StreamLost();

            Feed(40, 0);

            Assert.That(SavedImages(), Is.Empty);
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
            Assert.That(new RecorderCamera { Id = cameraId, Name = cameraName }.FolderName, Is.EqualTo(expected));
        }

        [Test]
        public void TheOwnFolderOfTheCameraHoldsItsDayFoldersDirectly()
        {
            var cameraFolder = Path.Combine(folder, "own");
            var camera = new RecorderCamera { Id = 1, Name = "Kamera", Folder = cameraFolder + "  " };
            var ownRecorder = new CameraMotionRecorder(camera, new MotionRecordingOptions { Folder = folder }, motionMeter, NullLogger.Instance, () => now);

            Assert.That(ownRecorder.CameraFolder, Is.EqualTo(cameraFolder));
        }

        [TestCase(null)]
        [TestCase("  ")]
        public void WithoutAnOwnFolderTheCameraGetsASubfolderOfTheDefaultFolder(string cameraFolder)
        {
            var options = new MotionRecordingOptions { Folder = folder };

            Assert.That(options.GetCameraFolder(new RecorderCamera { Id = 1, Name = "Kamera", Folder = cameraFolder }), Is.EqualTo(Path.Combine(folder, "Kamera")));
            Assert.That(new MotionRecordingOptions().GetCameraFolder(new RecorderCamera { Id = 1, Name = "Kamera", Folder = cameraFolder }), Is.Empty, "no folder at all: not recorded");
        }

        [Test]
        public void TheVideoHoldsEveryImageFromBeforeTheMotionToAfterIt()
        {
            recorder = CreateRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesBeforeMotion = 2, ImagesAfterMotion = 1, SaveVideo = true, SaveImages = true, VideoSecondsBeforeMotion = 1 });

            // An image every 0.25 s, every second one is compared. Motion at 2.0 s; the video starts 1 s before it (VideoSecondsBeforeMotion)
            // and ends with the image after it (2.5 s).
            FeedFrames(0, 0, 0, 0, 40, 0, 0);

            var videos = SavedFiles("*.avi");
            Assert.That(videos, Is.EqualTo(new[] { "10-00-01.000.avi" }));
            Assert.That(ReadVideoFrameCount(videos[0]), Is.EqualTo(7), "1.0 ... 2.5 s");
            Assert.That(recorder.SavedVideos, Is.EqualTo(1));
            Assert.That(SavedImages(), Is.EqualTo(new[] { "10-00-01.000.jpg", "10-00-01.500.jpg", "10-00-02.000.jpg", "10-00-02.500.jpg" }));
        }

        [Test]
        public void TheVideoStartsTheSetTimeBeforeTheMotion()
        {
            recorder = CreateRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesBeforeMotion = 10, ImagesAfterMotion = 1, VideoSecondsBeforeMotion = 0.5 });

            FeedFrames(0, 0, 0, 0, 40, 0, 0);

            var videos = SavedFiles("*.avi");
            Assert.That(videos, Is.EqualTo(new[] { "10-00-01.500.avi" }), "0.5 s before the motion at 2.0 s, whatever ImagesBeforeMotion is");
            Assert.That(ReadVideoFrameCount(videos[0]), Is.EqualTo(5), "1.5 ... 2.5 s");
            Assert.That(SavedImages(), Is.Empty, "only the video by default");
        }

        [Test]
        public void OnlyAVideoIsSavedWhenTheImagesAreNotWanted()
        {
            recorder = CreateRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesBeforeMotion = 2, ImagesAfterMotion = 1, SaveVideo = true, SaveImages = false });

            FeedFrames(0, 0, 0, 0, 40, 0, 0);

            Assert.That(SavedFiles("*.avi"), Has.Count.EqualTo(1));
            Assert.That(SavedImages(), Is.Empty);
        }

        [Test]
        public void ALongMotionIsSavedInSeveralVideos()
        {
            recorder = CreateRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesBeforeMotion = 0, ImagesAfterMotion = 1, SaveVideo = true, SaveImages = false, MaxVideoMinutes = 1 });

            // 100 s of motion.
            FeedFrames(Enumerable.Repeat(40.0, 200).Concat(new[] { 0.0, 0.0 }).ToArray());

            var videos = SavedFiles("*.avi");
            Assert.That(videos, Has.Count.EqualTo(2));
            Assert.That(videos.Sum(ReadVideoFrameCount), Is.EqualTo(401), "every image (0 ... 100 s) is in one of them");
        }

        [Test]
        public void AVideoIsContinuedInANewFileWhenTheSizeOfThePictureChanges()
        {
            recorder = CreateRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesBeforeMotion = 0, ImagesAfterMotion = 1, SaveVideo = true, SaveImages = false });

            foreach (var width in new byte[] { 100, 100, 200, 200, 200 })
            {
                motionMeter.Values.Enqueue(40);
                // Only the start of a JPEG: its header with the size.
                recorder.ProcessFrame(new byte[] { 0xFF, 0xD8, 0xFF, 0xC0, 0, 11, 8, 0, 50, 0, width, 1, 1, 0x11, 0, 0xFF, 0xD9 });
                now = now.AddSeconds(0.5);
            }
            recorder.StreamLost();

            var videos = SavedFiles("*.avi");
            Assert.That(videos.Select(ReadVideoFrameCount), Is.EqualTo(new[] { 2, 3 }));
            Assert.That(videos.Select(video => ReadAviHeader(video, 32)), Is.EqualTo(new[] { 100, 200 }), "the width");
        }

        [Test]
        public void AVideoInProgressIsFinishedWhenTheStreamIsLost()
        {
            recorder = CreateRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesBeforeMotion = 0, ImagesAfterMotion = 10, SaveVideo = true });

            FeedFrames(40, 40);
            recorder.StreamLost();

            Assert.That(SavedFiles("*.avi"), Has.Count.EqualTo(1));
            Assert.That(SavedFiles("*.part"), Is.Empty);
        }

        [Test]
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        [Platform("Win", Reason = "Locking a part of a file is only advisory elsewhere.")]
        public void AfterAWriteErrorTheMotionGoesOnInANewVideoAndTheInterruptedOneIsFinished()
        {
            recorder = CreateRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesAfterMotion = 1, SaveVideo = true });
            // Bigger than the buffer of the file: every image is written at once.
            var image = new byte[20001];
            image[0] = 0xFF;
            image[1] = 0xD8;
            FeedImages(image, 40, 40, 40, 40);

            var part = Path.Combine(folder, "Kamera", "2026-12-13", SavedFiles("*.part").Single());
            using (var blocker = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                blocker.Lock(0, Int64.MaxValue / 2);
                FeedImages(image, 40, 40);
            }
            Assert.That(SavedFiles("*.avi"), Is.Empty);

            // 15 s later both are tried again.
            FeedImages(image, Enumerable.Repeat(40.0, 30).Concat(new[] { 0.0, 0.0 }).ToArray());

            var videos = SavedFiles("*.avi");
            Assert.That(videos, Has.Count.EqualTo(2));
            Assert.That(SavedFiles("*.part"), Is.Empty);
            Assert.That(ReadVideoFrameCount(videos[0]), Is.GreaterThanOrEqualTo(3), "what was written before the error");
            Assert.That(ReadVideoFrameCount(videos[1]), Is.GreaterThanOrEqualTo(33), "the images of the error too");
            Assert.That(recorder.SavedVideos, Is.EqualTo(2));
            Assert.That(recorder.MotionCount, Is.EqualTo(1));
        }

        [Test]
        public void TheVideoStartsLaterWhenItsFolderIsNotAvailableAtTheStartOfTheMotion()
        {
            recorder = CreateRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesAfterMotion = 1, SaveVideo = true });
            Directory.CreateDirectory(folder);
            var blocker = Path.Combine(folder, "Kamera");
            File.WriteAllText(blocker, "a file in the place of the folder");

            FeedFrames(40, 40, 40);
            File.Delete(blocker);
            FeedFrames(40, 40, 40, 40, 0, 0);

            Assert.That(SavedFiles("*.avi"), Is.EqualTo(new[] { "10-00-00.000.avi" }), "the images since the start of the motion were kept");
            Assert.That(recorder.MotionCount, Is.EqualTo(1));
        }

        [Test]
        public void TheVideoGoesOnInANewOneWhenTheClockIsSetForward()
        {
            recorder = CreateRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesAfterMotion = 1, SaveVideo = true });

            FeedFrames(40, 40, 40);
            now = now.AddHours(1);
            FeedFrames(40, 40, 0, 0);

            var videos = SavedFiles("*.avi");
            Assert.That(videos, Is.EqualTo(new[] { "10-00-00.000.avi", "11-00-01.500.avi" }));
            Assert.That(videos.Select(ReadMicroSecondsPerFrame), Is.All.EqualTo(250000));
            Assert.That(recorder.MotionCount, Is.EqualTo(1));
        }

        [Test]
        public void TheSameSaveErrorIsLoggedOnceNotForEveryImage()
        {
            var logger = new ListLogger();
            recorder = new CameraMotionRecorder(new RecorderCamera { Id = 1, Name = "Kamera" },
                new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, SaveImages = true, SaveVideo = false }, motionMeter, logger, () => now) { WarmUp = TimeSpan.Zero };
            // A folder in the place of every image: the error message is different for each of them, it holds the path.
            for (var i = 0; i < 10; i++)
            {
                Directory.CreateDirectory(Path.Combine(folder, "Kamera", "2026-12-13", Start.AddSeconds(i / 2.0).ToString("HH-mm-ss.fff", CultureInfo.InvariantCulture) + ".jpg"));
            }

            Feed(Enumerable.Repeat(40.0, 10).ToArray());

            Assert.That(logger.Messages.Count(message => message.Contains("cannot save", StringComparison.Ordinal)), Is.EqualTo(1));
        }

        [Test]
        public void TheOwnThresholdsOfACameraReplaceTheCommonOnes()
        {
            var common = new MotionRecordingOptions { Folder = folder, MinimumChangedPercent = 1.5, NoiseThreshold = 25 };

            var own = common.ForCamera(new RecorderCamera { Id = 1, MinimumChangedPercent = 0.6, NoiseThreshold = 15 });
            var inherited = common.ForCamera(new RecorderCamera { Id = 2 });
            var outOfRange = common.ForCamera(new RecorderCamera { Id = 3, MinimumChangedPercent = 150, NoiseThreshold = 0 });

            Assert.That((own.MinimumChangedPercent, own.NoiseThreshold, own.Folder), Is.EqualTo((0.6, 15, folder)));
            Assert.That((inherited.MinimumChangedPercent, inherited.NoiseThreshold), Is.EqualTo((1.5, 25)));
            Assert.That((outOfRange.MinimumChangedPercent, outOfRange.NoiseThreshold), Is.EqualTo((100.0, 1)));
            Assert.That((common.MinimumChangedPercent, common.NoiseThreshold), Is.EqualTo((1.5, 25)), "the common options stay unchanged");
        }

        [Test]
        public void ACameraWithALowerOwnThresholdRecordsASmallerMotion()
        {
            var common = new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesAfterMotion = 1, MinimumChangedPercent = 1.5, SaveImages = true, SaveVideo = false };
            recorder = CreateRecorder(common.ForCamera(new RecorderCamera { Id = 1, Name = "Kamera", MinimumChangedPercent = 0.8 }));

            Feed(0, 1.0, 0);

            Assert.That(recorder.MotionCount, Is.EqualTo(1));
        }

        [Test]
        public void AChangeOfTheOwnThresholdsRestartsTheCamera()
        {
            var camera = new RecorderCamera { Id = 1, Name = "Kamera", Url = "http://camera/video" };
            var fingerprint = camera.Fingerprint;

            camera.MinimumChangedPercent = 0.8;
            Assert.That(camera.Fingerprint, Is.Not.EqualTo(fingerprint));
            fingerprint = camera.Fingerprint;

            camera.NoiseThreshold = 15;
            Assert.That(camera.Fingerprint, Is.Not.EqualTo(fingerprint));
        }

        [Test]
        public void TheBiggestChangeBelowTheThresholdIsLoggedOncePerMinute()
        {
            var logger = new ListLogger();
            recorder = new CameraMotionRecorder(new RecorderCamera { Id = 1, Name = "Kamera" },
                new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, MinimumChangedPercent = 1.5, SaveVideo = false }, motionMeter, logger, () => now)
            { WarmUp = TimeSpan.Zero };

            // 0.5 is below half of the threshold: not logged. 1.2 is logged at once, then 1.4 (the bigger one) only a minute later.
            Feed(0, 0.5, 1.2, 0, 1.0, 1.4, 0);
            Assert.That(logger.Messages, Has.Count.EqualTo(1));
            Assert.That(logger.Messages[0], Does.Contain("Change of 1.20% on camera 'Kamera' (id: 1) at 10:00:01").And.Contain("its threshold is 1.5%"));

            Feed(Enumerable.Repeat(0.0, 120).ToArray());
            Assert.That(logger.Messages, Has.Count.EqualTo(2));
            Assert.That(logger.Messages[1], Does.Contain("Change of 1.40% on camera 'Kamera' (id: 1) at 10:00:02"));
        }

        [Test]
        public void AMotionIsNotLoggedAsAChangeBelowTheThreshold()
        {
            var logger = new ListLogger();
            recorder = new CameraMotionRecorder(new RecorderCamera { Id = 1, Name = "Kamera" },
                new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesAfterMotion = 2, MinimumChangedPercent = 1.5, SaveVideo = false }, motionMeter, logger, () => now)
            { WarmUp = TimeSpan.Zero };

            // The 1.0 values belong to the motion (the images after it).
            Feed(0, 20, 1.0, 1.0, 0);

            Assert.That(logger.Messages.Where(message => message.StartsWith("Change of", StringComparison.Ordinal)), Is.Empty);
        }

        [Test]
        public void AContinuouslyRecordedCameraIsSavedWithoutMotionToo()
        {
            recorder = CreateContinuousRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesAfterMotion = 1, SaveVideo = false, MaxVideoMinutes = 1 });

            // 90 s with a motion in it: the video goes on through the motion, and it is continued in a new file after a minute.
            FeedFrames(Enumerable.Range(0, 180).Select(i => i >= 20 && i < 25 ? 30.0 : 0).ToArray());
            recorder.Dispose();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(recorder.MotionCount, Is.EqualTo(1));
                Assert.That(SavedFiles("*.avi"), Is.EqualTo(new[] { "10-00-00.000.avi", "10-01-00.250.avi" }));
                Assert.That(SavedFiles("*.avi").Sum(ReadVideoFrameCount), Is.EqualTo(360));
                Assert.That(SavedFiles("*.jpg"), Is.Empty);
            }
        }

        [Test]
        public void TheContinuousRecordingLeavesFreeSpaceForTheMotion()
        {
            long freeSpace = 1L << 30;
            recorder = CreateContinuousRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesAfterMotion = 1, VideoSecondsBeforeMotion = 0 });
            recorder.FreeSpace = _ => freeSpace;

            FeedFrames(0, 0, 0, 0);
            Assert.That(SavedFiles("*"), Is.Empty);

            // The motion is saved on the nearly full disk too.
            FeedFrames(30);
            Assert.That(SavedFiles("*"), Has.Count.EqualTo(1));
            FeedFrames(0, 0);
            recorder.StreamLost();

            freeSpace = 100L << 30;
            now = now.AddSeconds(20);
            var count = SavedFiles("*.avi").Count;
            FeedFrames(0, 0);
            recorder.Dispose();
            Assert.That(SavedFiles("*.avi"), Has.Count.EqualTo(count + 1));
        }

        [Test]
        public void AfterALostStreamTheContinuousRecordingGoesOnInANewVideo()
        {
            recorder = CreateContinuousRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2 });

            FeedFrames(0, 0);
            recorder.StreamLost();
            Assert.That(SavedFiles("*"), Is.EqualTo(new[] { "10-00-00.000.avi" }));

            now = now.AddSeconds(5);
            FeedFrames(0, 0);
            recorder.Dispose();
            Assert.That(SavedFiles("*"), Is.EqualTo(new[] { "10-00-00.000.avi", "10-00-06.000.avi" }));
        }

        [Test]
        public void TheVideoOfAMotionHasTheSoundFromItsBeginning()
        {
            recorder = new CameraMotionRecorder(new RecorderCamera { Id = 1, Name = "Kamera", Sound = true }, new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2, ImagesAfterMotion = 1, VideoSecondsBeforeMotion = 1 },
                motionMeter, NullLogger.Instance, () => now) { WarmUp = TimeSpan.Zero };

            // 10 s without motion, then a motion: the sound of the first seconds is not in the video.
            for (var i = 0; i < 24; i++)
            {
                recorder.AddSound(Enumerable.Repeat(i < 16 ? (byte)1 : (byte)2, 8000).ToArray(), TimeSpan.Zero);
                FeedFrames(i >= 20 && i < 22 ? 30 : 0);
            }
            recorder.Dispose();

            var file = File.ReadAllBytes(Directory.GetFiles(folder, "*.avi", SearchOption.AllDirectories).Single());
            var text = System.Text.Encoding.Latin1.GetString(file);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(text.Contains("auds", StringComparison.Ordinal), Is.True);
                Assert.That(text.Contains(new String('\u0002', 8000), StringComparison.Ordinal), Is.True, "the sound of the video");
                Assert.That(text.Contains(new String('\u0001', 100), StringComparison.Ordinal), Is.False, "the sound of the time before it");
            }
        }

        [Test]
        public void WithoutTheSoundSettingTheVideoHasNoSound()
        {
            recorder = CreateContinuousRecorder(new MotionRecordingOptions { Folder = folder, ImagesPerSecond = 2 });

            recorder.AddSound(new byte[8000], TimeSpan.Zero);
            FeedFrames(0, 0);
            recorder.AddSound(new byte[8000], TimeSpan.Zero);
            FeedFrames(0, 0);
            recorder.Dispose();

            var text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(Directory.GetFiles(folder, "*.avi", SearchOption.AllDirectories).Single()));
            Assert.That(text, Does.Not.Contain("auds").And.Not.Contain("01wb"));
        }

        private CameraMotionRecorder CreateContinuousRecorder(MotionRecordingOptions options)
        {
            return new CameraMotionRecorder(new RecorderCamera { Id = 1, Name = "Kamera", Continuous = true }, options, motionMeter, NullLogger.Instance, () => now) { WarmUp = TimeSpan.Zero, FreeSpace = _ => null };
        }

        private CameraMotionRecorder CreateRecorder(MotionRecordingOptions options)
        {
            return new CameraMotionRecorder(new RecorderCamera { Id = 1, Name = "Kamera" }, options, motionMeter, NullLogger.Instance, () => now) { WarmUp = TimeSpan.Zero };
        }

        private sealed class ListLogger : Microsoft.Extensions.Logging.ILogger
        {
            public List<string> Messages { get; } = new List<string>();

            public IDisposable BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

            public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            {
                Messages.Add(formatter(state, exception));
            }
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

        private void FeedImages(byte[] image, params double[] changedPercents)
        {
            foreach (var changedPercent in changedPercents)
            {
                motionMeter.Values.Enqueue(changedPercent);
                recorder.ProcessFrame(image);
                now = now.AddSeconds(0.5);
            }
        }

        /// <summary>Every value is a compared image (0.5 s apart), with an image between them that is not compared.</summary>
        private void FeedFrames(params double[] changedPercents)
        {
            foreach (var changedPercent in changedPercents)
            {
                motionMeter.Values.Enqueue(changedPercent);
                recorder.ProcessFrame(new byte[] { 0xFF, 0xD8, (byte)changedPercent, 0xFF, 0xD9 });
                now = now.AddSeconds(0.25);
                recorder.ProcessFrame(new byte[] { 0xFF, 0xD8, 1, 0xFF, 0xD9 });
                now = now.AddSeconds(0.25);
            }
        }

        private List<string> SavedFiles(string pattern)
        {
            var dayFolder = Path.Combine(folder, "Kamera", "2026-12-13");
            return Directory.Exists(dayFolder) ? Directory.GetFiles(dayFolder, pattern).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToList() : new List<string>();
        }

        /// <summary>The total frames of the main AVI header.</summary>
        private int ReadVideoFrameCount(string fileName)
        {
            return ReadAviHeader(fileName, 16);
        }

        private int ReadMicroSecondsPerFrame(string fileName)
        {
            return ReadAviHeader(fileName, 0);
        }

        private int ReadAviHeader(string fileName, int offset)
        {
            var data = File.ReadAllBytes(Path.Combine(folder, "Kamera", "2026-12-13", fileName));
            var avih = System.Text.Encoding.ASCII.GetString(data).IndexOf("avih", StringComparison.Ordinal);
            return (int)BitConverter.ToUInt32(data, avih + 8 + offset);
        }

        private IEnumerable<string> SavedImages()
        {
            var dayFolder = Path.Combine(folder, "Kamera", "2026-12-13");
            return Directory.Exists(dayFolder) ? Directory.GetFiles(dayFolder, "*.jpg").Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToList() : new List<string>();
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
