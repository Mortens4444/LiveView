using LiveView.Services.Serial;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;

namespace LiveView.Tests.Services.Serial
{
    [TestFixture]
    public class ConnectionKeeperTests
    {
        private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(10);

        private ConcurrentQueue<string> events;
        private volatile bool isPluggedIn;
        private volatile bool isOpen;
        private volatile int failedAttempts;

        [SetUp]
        public void SetUp()
        {
            events = new ConcurrentQueue<string>();
            isPluggedIn = true;
            isOpen = true;
            failedAttempts = 0;
        }

        [Test]
        public void ALostConnectionIsOpenedAgainEveryTime()
        {
            using (var keeper = CreateKeeper())
            {
                keeper.Start();
                for (var i = 1; i <= 2; i++)
                {
                    Unplug();
                    WaitFor(() => failedAttempts >= 3);
                    isPluggedIn = true;
                    WaitFor(() => events.Count == 2 * i);
                }
            }

            Assert.That(events, Is.EqualTo(new[] { "lost", "connected again", "lost", "connected again" }));
        }

        [Test]
        public void ADeviceThatWasNotThereAtTheStartIsConnectedLater()
        {
            Unplug();
            using (var keeper = CreateKeeper())
            {
                keeper.Start();
                WaitFor(() => failedAttempts >= 3);
                Assert.That(events, Is.Empty);

                isPluggedIn = true;
                WaitFor(() => !events.IsEmpty);
            }

            Assert.That(events, Is.EqualTo(new[] { "connected again" }));
        }

        [Test]
        public void AnExceptionDoesNotEndTheWatching()
        {
            using (var keeper = CreateKeeper(onLost: () => throw new InvalidOperationException("The log cannot be written.")))
            {
                keeper.Start();
                isOpen = false;
                WaitFor(() => !events.IsEmpty);
            }

            Assert.That(events, Is.EqualTo(new[] { "connected again" }));
        }

        [Test]
        public void NothingIsOpenedAfterTheDisposal()
        {
            var keeper = CreateKeeper();
            keeper.Start();
            keeper.Dispose();
            isOpen = false;
            Thread.Sleep(200);

            Assert.That(isOpen, Is.False);
            Assert.That(events, Is.Empty);
        }

        [Test]
        public void AKeyboardThatIsNotThereIsReportedAndCanBeDisposed()
        {
            const string missingPort = "COM250";
            Assume.That(System.IO.Ports.SerialPort.GetPortNames().Contains(missingPort), Is.False);

            using (var keyboard = new KBD300A(missingPort, message => true, null))
            {
                Assert.That(keyboard.Connect, Throws.InstanceOf<IOException>());
            }
        }

        private ConnectionKeeper CreateKeeper(Action onLost = null)
        {
            return new ConnectionKeeper(() => isOpen, Open, onLost ?? (() => events.Enqueue("lost")), () => events.Enqueue("connected again"), CheckInterval);
        }

        private void Open()
        {
            if (!isPluggedIn)
            {
                failedAttempts++;
                throw new IOException("The port does not exist.");
            }
            isOpen = true;
        }

        private void Unplug()
        {
            failedAttempts = 0;
            isPluggedIn = false;
            isOpen = false;
        }

        private static void WaitFor(Func<bool> condition)
        {
            Assert.That(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5)), Is.True);
        }
    }
}
