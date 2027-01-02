using LiveView.Core.Services.Pipe;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace CameraForms.Tests.Services
{
    /// <summary>Without a COM port and without a window.</summary>
    [TestFixture]
    public class Kbd300AForwarderTests
    {
        private const int TimeoutInMs = 30000;

        private string pipeName;
        private BlockingCollection<string> received;
        private KBD300ASimulatorServer server;

        [SetUp]
        public void SetUp()
        {
            pipeName = $"KBD300A_Test_{Guid.NewGuid():N}";
            received = new BlockingCollection<string>();
            server = new KBD300ASimulatorServer();
        }

        [TearDown]
        public void TearDown()
        {
            server.Stop();
            received.Dispose();
        }

        [Test]
        public void TheMessagesArriveInOrder()
        {
            Start(server, "camera");
            using (var forwarder = new Kbd300AForwarder(pipeName))
            {
                var messages = new[] { "32La", "~La", "sa", @"2\a" };
                forwarder.Send(null);
                foreach (var message in messages)
                {
                    forwarder.Send(message);
                }

                foreach (var expected in messages)
                {
                    Assert.That(Take(), Is.EqualTo($"camera: {expected}"));
                }
            }
        }

        [Test]
        public void TheSelectedCameraGetsTheMessages()
        {
            Start(server, "common");
            var selected = new KBD300ASimulatorServer();
            selected.StartPipeServerAsync(KBD300ASimulatorServer.GetCameraPipeName(pipeName, 12), Receive("camera 12"));
            using (var forwarder = new Kbd300AForwarder(pipeName))
            {
                forwarder.Send("Ta");
                forwarder.Send("12#a");
                forwarder.Send("~Ta");

                // Two windows receive them, so only the order of the messages of one window is sure.
                var messages = Enumerable.Range(0, 4).Select(_ => Take()).ToList();
                Assert.That(messages.Where(message => message.StartsWith("common")), Is.EqualTo(new[] { "common: Ta", "common: sa" }));
                Assert.That(messages.Where(message => message.StartsWith("camera 12")), Is.EqualTo(new[] { "camera 12: 12#a", "camera 12: ~Ta" }));
            }
            selected.Stop();
        }

        [TestCase("32La", "sa")]
        [TestCase("Ta", "sa")]
        [TestCase("32La,~La", null)]
        [TestCase("32La,32Ua,sa", null)]
        [TestCase("32La,32Ua,~La", "sa")]
        [TestCase(@"2\a", null)]
        public void ACameraThatIsMovingIsStoppedWhenAnotherOneIsSelected(string messages, string expectedStop)
        {
            Start(server, "common");
            var selected = new KBD300ASimulatorServer();
            selected.StartPipeServerAsync(KBD300ASimulatorServer.GetCameraPipeName(pipeName, 12), Receive("camera 12"));
            using (var forwarder = new Kbd300AForwarder(pipeName))
            {
                foreach (var message in messages.Split(','))
                {
                    forwarder.Send(message);
                    Assert.That(Take(), Is.EqualTo($"common: {message}"));
                }

                forwarder.Send("12#a");
                var expected = expectedStop == null ? new[] { "camera 12: 12#a" } : new[] { "camera 12: 12#a", $"common: {expectedStop}" };
                Assert.That(expected.Select(_ => Take()).ToList(), Is.EquivalentTo(expected));
                Assert.That(received.TryTake(out var more, 200), Is.False, more);
            }
            selected.Stop();
        }

        [Test]
        public void NoMessageIsLost()
        {
            const int count = 2000;
            Start(server, "camera");
            using (var forwarder = new Kbd300AForwarder(pipeName))
            {
                for (var i = 0; i < count; i++)
                {
                    forwarder.Send($"{i}La");
                }

                for (var i = 0; i < count; i++)
                {
                    Assert.That(Take(), Is.EqualTo($"camera: {i}La"));
                }
            }
        }

        [Test]
        public void OldMessagesAreNotSentToACameraWindowOpenedLater()
        {
            using (var forwarder = new Kbd300AForwarder(pipeName))
            {
                for (var i = 0; i < 100; i++)
                {
                    forwarder.Send("32La");
                }
                Thread.Sleep(3000);

                Start(server, "camera");
                forwarder.Send("sa");
                Assert.That(Take(), Is.EqualTo("camera: sa"));
            }
        }

        [Test]
        public void DisposeDoesNotWaitForACameraWindow()
        {
            var forwarder = new Kbd300AForwarder(pipeName);
            forwarder.Send("32La");
            Thread.Sleep(200);

            var stopwatch = Stopwatch.StartNew();
            forwarder.Dispose();
            forwarder.Dispose();
            Assert.That(stopwatch.ElapsedMilliseconds, Is.LessThan(5000));
        }

        private void Start(KBD300ASimulatorServer pipeServer, string name)
        {
            pipeServer.StartPipeServerAsync(pipeName, Receive(name));
        }

        private Func<string, bool> Receive(string name)
        {
            return message =>
            {
                received.Add($"{name}: {message}");
                return true;
            };
        }

        private string Take()
        {
            return received.TryTake(out var message, TimeoutInMs) ? message : null;
        }
    }
}
