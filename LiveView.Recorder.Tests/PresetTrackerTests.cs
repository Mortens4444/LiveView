using LiveView.Recording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class PresetTrackerTests
    {
        private const string Preset1 = "http://camera/decoder_control.cgi?command=31";
        private const string Preset2 = "http://camera/decoder_control.cgi?command=33";
        private const string Preset3 = "http://camera/decoder_control.cgi?command=35";

        private static readonly DateTime Start = new DateTime(2026, 12, 23, 12, 0, 0);
        private static readonly MotionRegion AtTheBottom = new MotionRegion(100, 0.5, 0.9, 0, 0.8, 0, 0);
        private static readonly MotionRegion InTheMiddle = new MotionRegion(100, 0.5, 0.5, 0, 0.05, 0, 0);

        private List<string> sent;
        private DateTime now;
        private string error;
        private PresetTracker tracker;

        [SetUp]
        public void SetUp()
        {
            sent = new List<string>();
            now = Start;
            error = null;
            tracker = new PresetTracker(new RecorderCamera { Id = 1, Name = "Kamera" }, new PresetTrackingOptions
            {
                HomeUrl = Preset1,
                BottomExitUrls = new List<string> { Preset3 },
                ReturnUrls = new List<string> { Preset2, Preset1 },
                MoveSeconds = 5,
                ReturnAfterSeconds = 10
            }.Normalize(), url =>
            {
                sent.Add(url);
                return Task.FromResult(error);
            }, NullLogger.Instance);
        }

        [Test]
        public void TheCameraStartsAtItsHomePosition()
        {
            Assert.That(Feed(false).Single(), Is.True, "moving");
            Assert.That(sent, Is.EqualTo(new[] { Preset1 }));

            Assert.That(Feed(Enumerable.Repeat(false, 9).ToArray()).Last(), Is.True, "still moving at 4.5 s");
            Assert.That(Feed(false).Single(), Is.False, "arrived at 5 s");
        }

        [Test]
        public void SomeoneLeavingAtTheBottomIsFollowedAndTheCameraComesBackTheWayBack()
        {
            ArriveHome();

            // Walks down and out of the picture: motion at the bottom, then 1 s without motion.
            Feed(InTheMiddle, InTheMiddle, AtTheBottom);
            Assert.That(Feed(false).Single(), Is.False);
            Assert.That(Feed(false).Single(), Is.True, "1 s quiet: left the picture");
            Assert.That(sent, Is.EqualTo(new[] { Preset1, Preset3 }));

            // 5 s move, then 10 s without motion at preset 3: back through preset 2 to preset 1, waiting for each move.
            Feed(Enumerable.Repeat(false, 9 + 20).ToArray());
            Assert.That(sent, Is.EqualTo(new[] { Preset1, Preset3 }), "not yet: 10 s quiet after the arrival");
            Assert.That(Feed(false).Single(), Is.True);
            Assert.That(sent, Is.EqualTo(new[] { Preset1, Preset3, Preset2 }));
            Feed(Enumerable.Repeat(false, 10).ToArray());
            Assert.That(sent, Is.EqualTo(new[] { Preset1, Preset3, Preset2, Preset1 }));
        }

        [Test]
        public void TheCameraDoesNotWaitAnHourWhenTheClockIsSetBack()
        {
            Assert.That(Feed(false).Single(), Is.True, "moving to its home position");
            now = now.AddHours(-1);
            tracker.ClockSetBack(TimeSpan.FromHours(1));

            Assert.That(Feed(Enumerable.Repeat(false, 10).ToArray()).Last(), Is.False, "arrived after 5 s");
        }

        [Test]
        public void ThePositionTheCameraDidNotTakeIsSentAgain()
        {
            error = "The camera did not answer (timeout).";
            Feed(false);
            Assert.That(sent, Is.EqualTo(new[] { Preset1 }));

            // After 10 s, then after twice as long.
            Feed(Enumerable.Repeat(false, 21).ToArray());
            Assert.That(sent, Is.EqualTo(new[] { Preset1, Preset1 }));
            error = null;
            Feed(Enumerable.Repeat(false, 38).ToArray());
            Assert.That(sent, Has.Count.EqualTo(2), "not yet");
            Feed(Enumerable.Repeat(false, 4).ToArray());
            Assert.That(sent, Is.EqualTo(new[] { Preset1, Preset1, Preset1 }));

            Feed(Enumerable.Repeat(false, 10000).ToArray());
            Assert.That(sent, Has.Count.EqualTo(3), "the camera took it");
        }

        [Test]
        public void AFailedPositionOnTheWayIsNotSentAgainTheNextOneFollowsIt()
        {
            ArriveHome();
            Feed(InTheMiddle, InTheMiddle, AtTheBottom);
            Feed(Enumerable.Repeat(false, 2 + 9 + 20).ToArray());
            error = "The camera did not answer (timeout).";
            Feed(false);
            Assert.That(sent.Last(), Is.EqualTo(Preset2));
            error = null;

            Feed(Enumerable.Repeat(false, 200).ToArray());

            Assert.That(sent, Is.EqualTo(new[] { Preset1, Preset3, Preset2, Preset1 }));
        }

        [TestCase(1.0)]
        [TestCase(1.5)]
        [TestCase(3.0)]
        public void SomeoneLeavingAtTheBottomIsFollowedWhenTheImagesAreComparedRarely(double secondsBetweenImages)
        {
            ArriveHome();

            foreach (var region in new[] { InTheMiddle, InTheMiddle, AtTheBottom, null })
            {
                _ = tracker.Process(now, region != null, region ?? MotionRegion.None);
                now = now.AddSeconds(secondsBetweenImages);
            }

            Assert.That(sent, Is.EqualTo(new[] { Preset1, Preset3 }));
        }

        [Test]
        public void MotionAtTheExitPositionKeepsTheCameraThere()
        {
            ArriveHome();
            Feed(InTheMiddle, AtTheBottom);
            Feed(false, false);
            Feed(Enumerable.Repeat(false, 10).ToArray());

            // Someone moves at preset 3 for 30 s: the camera stays, and goes back 10 s after the last motion.
            Feed(Enumerable.Repeat(true, 60).ToArray());
            Feed(Enumerable.Repeat(false, 19).ToArray());
            Assert.That(sent.Last(), Is.EqualTo(Preset3));
            Feed(false);
            Assert.That(sent.Last(), Is.EqualTo(Preset2));
        }

        [Test]
        public void SomeoneComingInAtTheBottomIsNotLeaving()
        {
            ArriveHome();

            // 2026-12-23 11:30:20: one image of change in the bottom left corner, then nothing for 1.5 s (came in and stopped).
            Feed(new MotionRegion(89, 0.12, 0.91, 0, 0.97, 0.84, 0));
            Feed(Enumerable.Repeat(false, 10).ToArray());
            // Came in at the bottom and stayed at the bottom.
            Feed(AtTheBottom, AtTheBottom, AtTheBottom);
            Feed(Enumerable.Repeat(false, 10).ToArray());

            Assert.That(sent, Is.EqualTo(new[] { Preset1 }));
        }

        [Test]
        public void SomeoneComingTowardsTheCameraAndLeavingAtTheBottomIsFollowed()
        {
            ArriveHome();

            // 2026-12-23 10:32:34: the center of the change came down from 0.29 to 0.91, the last change was all at the bottom.
            Feed(new MotionRegion(160, 0.24, 0.29, 0.38, 0, 0.22, 0), new MotionRegion(226, 0.23, 0.56, 0.06, 0.03, 0.31, 0),
                new MotionRegion(250, 0.27, 0.71, 0, 0.22, 0.18, 0), new MotionRegion(81, 0.40, 0.91, 0, 1, 0, 0));
            Feed(false, false);

            Assert.That(sent, Is.EqualTo(new[] { Preset1, Preset3 }));
        }

        [Test]
        public void AMotionThatEndsInTheMiddleOfThePictureDoesNotMoveTheCamera()
        {
            ArriveHome();

            Feed(InTheMiddle, InTheMiddle);
            Feed(Enumerable.Repeat(false, 40).ToArray());

            Assert.That(sent, Is.EqualTo(new[] { Preset1 }));
        }

        [Test]
        public void WithoutAWayBackTheCameraGoesStraightHome()
        {
            var options = new PresetTrackingOptions { HomeUrl = Preset1, BottomExitUrls = new List<string> { Preset3 } }.Normalize();

            Assert.That(options.GetReturnSteps(), Is.EqualTo(new[] { Preset1 }));
        }

        [Test]
        public void TheChangeOfTheTrackingRestartsTheCamera()
        {
            var camera = new RecorderCamera { Id = 1, Name = "Kamera", Tracking = new PresetTrackingOptions { HomeUrl = Preset1 }.Normalize() };
            var fingerprint = camera.Fingerprint;

            camera.Tracking.ReturnUrls.Add(Preset2);

            Assert.That(camera.Fingerprint, Is.Not.EqualTo(fingerprint));
        }

        [Test]
        public void TheDetectorTellsWhereThePictureChanged()
        {
            var detector = new MotionDetector { CompensateBrightness = false };
            var still = new byte[MotionDetector.SampleLength];
            var moved = new byte[MotionDetector.SampleLength];
            // A changed block in the bottom rows, in the middle.
            for (var y = MotionDetector.SampleHeight - 6; y < MotionDetector.SampleHeight; y++)
            {
                for (var x = 28; x < 36; x++)
                {
                    moved[(y * MotionDetector.SampleWidth) + x] = 200;
                }
            }

            detector.Measure(still);
            detector.Measure(moved);

            var region = detector.LastRegion;
            Assert.That(region.ChangedPixels, Is.EqualTo(48));
            Assert.That(region.BottomShare, Is.EqualTo(1));
            Assert.That(region.TopShare, Is.Zero);
            Assert.That(region.CenterX, Is.EqualTo(0.5).Within(0.01));
            Assert.That(region.CenterY, Is.GreaterThan(0.9));
        }

        [Test]
        public void TheRecorderDoesNotTakeTheTurningPictureForMotion()
        {
            var meter = new QueueMotionMeter();
            var recorder = new CameraMotionRecorder(new RecorderCamera { Id = 1, Name = "Kamera" },
                new MotionRecordingOptions { Folder = System.IO.Path.GetTempPath(), ImagesPerSecond = 2, SaveVideo = false, SaveImages = false }, meter, NullLogger.Instance, () => now)
            {
                WarmUp = TimeSpan.Zero,
                Tracker = tracker
            };

            // The camera turns to its home position for 5 s: big changes, no motion.
            for (var i = 0; i < 10; i++)
            {
                meter.Values.Enqueue(50);
                recorder.ProcessFrame(new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 });
                now = now.AddSeconds(0.5);
            }

            Assert.That(recorder.MotionCount, Is.Zero);
            Assert.That(meter.Resets, Is.EqualTo(10));
        }

        private void ArriveHome()
        {
            Feed(Enumerable.Repeat(false, 11).ToArray());
            Assert.That(sent, Is.EqualTo(new[] { Preset1 }));
        }

        private bool[] Feed(params bool[] motions)
        {
            return motions.Select(motion => Step(motion, motion ? InTheMiddle : MotionRegion.None)).ToArray();
        }

        private bool[] Feed(params MotionRegion[] regions)
        {
            return regions.Select(region => Step(true, region)).ToArray();
        }

        private bool Step(bool motion, MotionRegion region)
        {
            var moving = tracker.Process(now, motion, region);
            now = now.AddSeconds(0.5);
            return moving;
        }

        private sealed class QueueMotionMeter : IMotionMeter
        {
            public Queue<double?> Values { get; } = new Queue<double?>();

            public int Resets { get; private set; }

            public double? Measure(byte[] jpeg)
            {
                return Values.Dequeue();
            }

            public void Reset()
            {
                Resets++;
            }
        }
    }
}
