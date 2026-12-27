using LiveView.Core.Services.Pipe;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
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

                Assert.That(Take(), Is.EqualTo("common: Ta"));
                Assert.That(Take(), Is.EqualTo("camera 12: 12#a"));
                Assert.That(Take(), Is.EqualTo("camera 12: ~Ta"));
            }
            selected.Stop();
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
