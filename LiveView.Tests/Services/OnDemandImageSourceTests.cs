using LiveView.Agent.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Threading;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class OnDemandImageSourceTests
    {
        private static readonly byte[] Image = { 1 };

        private ICaptureDevice device;
        private OnDemandImageSource source;
        private bool isWatched;

        [SetUp]
        public void SetUp()
        {
            isWatched = false;
            device = Substitute.For<ICaptureDevice>();
            device.Open().Returns(true);
            device.Read().Returns(Image);
            source = new OnDemandImageSource(device, NullLogger.Instance) { IsWatched = () => isWatched, CloseDelay = TimeSpan.Zero, RetryDelay = TimeSpan.Zero };
        }

        [TearDown]
        public void TearDown()
        {
            source.Dispose();
            device.Dispose();
        }

        [Test]
        public void ACameraIsOpenOnlyWhileSomebodyWatchesIt()
        {
            Assert.That(Capture(), Is.Null);
            device.DidNotReceive().Open();

            isWatched = true;
            Assert.That((Capture(), Capture()), Is.EqualTo((Image, Image)));
            device.Received(1).Open();
            device.DidNotReceive().Close();

            isWatched = false;
            Assert.That((Capture(), Capture()), Is.EqualTo(((byte[])null, (byte[])null)));
            device.Received(1).Close();

            isWatched = true;
            Assert.That(Capture(), Is.EqualTo(Image));
            device.Received(2).Open();
        }

        [Test]
        public void ItStaysOpenForAWatcherThatConnectsAgain()
        {
            source.CloseDelay = TimeSpan.FromMinutes(1);
            isWatched = true;
            Capture();
            isWatched = false;
            Capture();
            isWatched = true;
            Capture();

            device.Received(1).Open();
            device.DidNotReceive().Close();
        }

        [Test]
        public void ACameraThatCannotBeOpenedIsTriedAgainLater()
        {
            device.Open().Returns(false, true);
            source.RetryDelay = TimeSpan.FromMilliseconds(200);
            isWatched = true;

            Assert.That((Capture(), Capture()), Is.EqualTo(((byte[])null, (byte[])null)));
            device.Received(1).Open();

            Thread.Sleep(250);
            Assert.That(Capture(), Is.EqualTo(Image));
        }

        [Test]
        public void ACameraThatSendsNoImageIsOpenedAgain()
        {
            device.Read().Returns(null, Image);
            isWatched = true;

            Assert.That((Capture(), Capture()), Is.EqualTo(((byte[])null, Image)));
            device.Received(1).Close();
            device.Received(2).Open();
        }

        [Test]
        public void AfterDisposingItIsNotOpenedAgain()
        {
            isWatched = true;
            source.Dispose();

            Assert.That(Capture(), Is.Null);
            device.DidNotReceive().Open();
            device.Received(1).Dispose();
        }

        private byte[] Capture() => source.CaptureAsync(CancellationToken.None).Result;
    }
}
