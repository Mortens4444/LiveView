using LiveView.Recording;
using NUnit.Framework;
using System.Linq;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class RecorderMotionTrackerTests
    {
        private RecorderMotionTracker tracker;

        [SetUp]
        public void SetUp()
        {
            tracker = new RecorderMotionTracker();
        }

        [Test]
        public void AMotionIsReportedOnceAtItsStart()
        {
            Assert.That(Update(Camera(1, false, 0), Camera(2, false, 0)), Is.Empty);
            Assert.That(Update(Camera(1, true, 1), Camera(2, false, 0)), Is.EqualTo(new[] { 1 }));
            Assert.That(Update(Camera(1, true, 1), Camera(2, false, 0)), Is.Empty);
            Assert.That(Update(Camera(1, false, 1), Camera(2, false, 0)), Is.Empty);
            Assert.That(Update(Camera(1, true, 2), Camera(2, false, 0)), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void AMotionBetweenTwoQueriesIsReported()
        {
            Update(Camera(1, false, 3));

            Assert.That(Update(Camera(1, false, 4)), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void AtTheFirstStatusOnlyAMotionInProgressIsReported()
        {
            Assert.That(Update(Camera(1, false, 5), Camera(2, true, 5)), Is.EqualTo(new[] { 2 }));
        }

        [Test]
        public void AfterAResetTheEarlierMotionsAreNotReported()
        {
            Update(Camera(1, false, 1));
            tracker.Reset();

            Assert.That(Update(Camera(1, false, 4)), Is.Empty);
        }

        [Test]
        public void ARecorderWithoutAMotionCountIsFollowedByItsMotionState()
        {
            Update(Camera(1, false, 0));

            Assert.That(Update(Camera(1, true, 0)), Is.EqualTo(new[] { 1 }));
            Assert.That(Update(Camera(1, true, 0)), Is.Empty);
        }

        [Test]
        public void ARestartedRecorderReportsOnlyItsNewMotions()
        {
            Update(Camera(1, false, 5));

            Assert.That(Update(Camera(1, false, 0)), Is.Empty);
            Assert.That(Update(Camera(1, true, 1)), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void AMissingAnswerDoesNotRepeatTheMotion()
        {
            Update(Camera(1, true, 1));

            Assert.That(tracker.Update(null), Is.Empty);
            Assert.That(Update(Camera(1, true, 1)), Is.Empty);
        }

        private int[] Update(params RecorderCameraStatus[] cameras)
        {
            return tracker.Update(new RecorderStatus { Cameras = cameras.ToList() }).Select(camera => camera.Id).ToArray();
        }

        private static RecorderCameraStatus Camera(int id, bool motion, int motionCount)
        {
            return new RecorderCameraStatus { Id = id, Recorded = true, Motion = motion, MotionCount = motionCount };
        }
    }
}
