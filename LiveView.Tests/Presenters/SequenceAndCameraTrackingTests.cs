using LiveView.Core.Dto;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Network.Commands;
using LiveView.Presenters;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Net.Sockets;

namespace LiveView.Tests.Presenters
{
    [TestFixture]
    [NonParallelizable]
    public class SequenceAndCameraTrackingTests
    {
        private readonly List<Socket> sockets = new List<Socket>();

        [TearDown]
        public void TearDown()
        {
            Globals.SequenceProcesses.Clear();
            Globals.CameraProcessInfo.Clear();
            Globals.CameraProcesses.Clear();
            DisplayManager.RemoteDisplays.Clear();
            sockets.ForEach(socket => socket.Dispose());
            sockets.Clear();
        }

        [Test]
        public void AClosedSequenceIsNotWatchedAnyMore()
        {
            Globals.SequenceProcesses["10.0.0.1:1"] = new SequenceProcessInfo { SequenceSocket = CreateSocket(), SequenceId = 1 };
            Globals.SequenceProcesses["10.0.0.1:2"] = new SequenceProcessInfo { SequenceSocket = CreateSocket(), SequenceId = 2 };

            ControlCenterPresenter.CloseSequence("10.0.0.1:1");
            ControlCenterPresenter.CloseSequence("not registered");

            Assert.That(Globals.SequenceProcesses.Keys, Is.EqualTo(new[] { "10.0.0.1:2" }));
        }

        [Test]
        public void OnlyTheSequencesOfTheDisplayAreClosed()
        {
            Globals.SequenceProcesses["10.0.0.1:1"] = new SequenceProcessInfo { SequenceSocket = CreateSocket(), DisplayId = 1 };
            Globals.SequenceProcesses["10.0.0.1:2"] = new SequenceProcessInfo { SequenceSocket = CreateSocket(), DisplayId = 2 };

            ControlCenterPresenter.CloseSequenceOnDisplay("2");

            Assert.That(Globals.SequenceProcesses.Keys, Is.EqualTo(new[] { "10.0.0.1:1" }));
        }

        [Test]
        public void ARegisteredSequenceReplacesTheOneThatHadItsAddress()
        {
            var socket = CreateSocket();
            Globals.SequenceProcesses["10.0.0.1:1"] = new SequenceProcessInfo { ProcessId = 1 };

            new RegisterSequenceCommand("10.0.0.1:1", "7", "3", "1", "True", "2", "0", socket, null).Execute();

            var sequence = Globals.SequenceProcesses["10.0.0.1:1"];
            using (Assert.EnterMultipleScope())
            {
                Assert.That(sequence.ProcessId, Is.EqualTo(2));
                Assert.That(sequence.SequenceSocket, Is.SameAs(socket));
                Assert.That(sequence.IsMdi, Is.True);
            }
        }

        [Test]
        public void TheSequenceOfAnAgentIsFoundAfterTheAgentReconnected()
        {
            var sequence = new SequenceProcessInfo { Agent = new Database.Models.Agent { Id = 5, ServerIp = "10.0.0.1", AgentPort = 1000 }, DisplayId = 2 };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(sequence.IsShownOn(CreateDisplay(2, 5)), Is.True);
                Assert.That(sequence.IsShownOn(CreateDisplay(1, 5)), Is.False);
                Assert.That(sequence.IsShownOn(CreateDisplay(2, 6)), Is.False);
                Assert.That(sequence.IsShownOn(new DisplayDto { DeviceName = @"\\.\DISPLAY2" }), Is.False);
                Assert.That(sequence.IsShownOn(null), Is.False);
            }
        }

        [Test]
        public void ALocalSequenceIsShownOnTheLocalDisplay()
        {
            var sequence = new SequenceProcessInfo { DisplayId = 2 };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(sequence.IsShownOn(new DisplayDto { DeviceName = @"\\.\DISPLAY2" }), Is.True);
                Assert.That(sequence.IsShownOn(CreateDisplay(2, 5)), Is.False);
            }
        }

        [Test]
        public void TheCameraOfTheControlCenterIsControlledFirst()
        {
            var cameras = new Dictionary<Socket, CameraProcessInfo>
            {
                [CreateSocket()] = new CameraProcessInfo { ProcessId = 1 },
                [CreateSocket()] = new CameraProcessInfo { ProcessId = 2, DisplayId = 1 },
                [CreateSocket()] = new CameraProcessInfo { ProcessId = 3, DisplayId = 1 }
            };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(MainPresenter.GetFullScreenInfo(cameras, 3).Value.ProcessId, Is.EqualTo(3));
                Assert.That(MainPresenter.GetFullScreenInfo(cameras, 1).Value.ProcessId, Is.EqualTo(2));
                Assert.That(MainPresenter.GetFullScreenInfo(cameras, null).Value.ProcessId, Is.EqualTo(2));
                Assert.That(MainPresenter.GetFullScreenInfo(new Dictionary<Socket, CameraProcessInfo>(), 3).Key, Is.Null);
            }
        }

        [TestCase(5, "127.0.0.1:5000", 1L, true)]
        [TestCase(6, "127.0.0.1:5000", 1L, false, Description = "Another camera.")]
        [TestCase(5, "192.0.2.1:5000", 1L, false, Description = "On the computer of an agent.")]
        [TestCase(5, "127.0.0.1:5000", null, false, Description = "Not in full screen.")]
        public void ACameraInFullScreenOnThisComputerNeedsNoMotionWindow(int cameraId, string endPoint, long? displayId, bool expected)
        {
            var cameras = new[] { new CameraProcessInfo { CameraId = null, DisplayId = 1 }, new CameraProcessInfo { CameraId = cameraId, LocalEndPoint = endPoint, DisplayId = displayId } };

            Assert.That(MainPresenter.IsOpenInFullScreen(cameras, 5), Is.EqualTo(expected));
        }

        [Test]
        public void ACameraThatClosedItselfIsRemovedFromTheProcessesOfItsAgentOnly()
        {
            var socket = CreateSocket();
            Globals.CameraProcessInfo[socket] = new CameraProcessInfo { ProcessId = 10, LocalEndPoint = "10.0.0.1:5000" };
            Globals.CameraProcesses["10.0.0.1:4445"] = 10;
            Globals.CameraProcesses["10.0.0.2:4445"] = 10;

            Globals.RemoveCamera(socket);
            Globals.RemoveCamera(CreateSocket());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Globals.CameraProcessInfo, Is.Empty);
                Assert.That(Globals.CameraProcesses.Keys, Is.EqualTo(new[] { "10.0.0.2:4445" }));
            }
        }

        [Test]
        public void AnUnregisteredDisplayIsRemoved()
        {
            var display = CreateDisplay(1, 5);
            DisplayManager.RemoteDisplays.Add(CreateDisplay(1, 5));
            DisplayManager.RemoteDisplays.Add(CreateDisplay(2, 5));

            new UnregisterDisplayCommand(display.Serialize()).Execute();
            new UnregisterDisplayCommand(display.Serialize()).Execute();

            Assert.That(DisplayManager.RemoteDisplays, Has.Count.EqualTo(1));
            Assert.That(DisplayManager.RemoteDisplays[0].GetId(), Is.EqualTo(2));
        }

        private static DisplayDto CreateDisplay(int number, long agentId) =>
            new DisplayDto { DeviceName = $@"\\.\DISPLAY{number}", Host = "10.0.0.1:2000", AgentId = agentId };

        private Socket CreateSocket()
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            sockets.Add(socket);
            return socket;
        }
    }
}
