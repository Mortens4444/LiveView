using Database.Interfaces;
using Database.Models;
using LiveView.Core.Interfaces;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Presenters;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Net;
using System.Net.Sockets;
using NetworkServer = Mtf.Network.Server;

namespace LiveView.Tests.Presenters
{
    /// <summary>A camera window or a sequence may stop at any time: LiveView still has its connection for a moment, but nothing can be sent on it.</summary>
    [TestFixture]
    [NonParallelizable]
    public class StoppedWindowTests
    {
        private const string Key = "1";

        private Socket stoppedWindow;

        [SetUp]
        public void SetUp()
        {
            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            using (var window = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
            {
                listener.Start();
                window.Connect(listener.LocalEndpoint);
                stoppedWindow = listener.AcceptSocket();
                // As Windows closes the connection of a killed process: it is reset.
                window.LingerState = new LingerOption(true, 0);
            }
            _ = stoppedWindow.Poll(TimeSpan.FromSeconds(10), SelectMode.SelectRead);
            Globals.Server = new NetworkServer();
        }

        [TearDown]
        public void TearDown()
        {
            Globals.CameraProcessInfo.Clear();
            Globals.SequenceProcesses.Clear();
            Globals.Server.Dispose();
            Globals.Server = null;
            stoppedWindow.Dispose();
        }

        [Test]
        public void TheConnectionOfAStoppedWindowSeemsToBeOpen()
        {
            Assert.That(stoppedWindow.Connected, Is.True);
            Assert.That(() => Globals.Server.SendMessageToClient(stoppedWindow, "Close", true), Throws.InstanceOf<SocketException>());
        }

        [Test]
        public void AnotherCameraCanBeOpened()
        {
            Globals.CameraProcessInfo[stoppedWindow] = new CameraProcessInfo { ProcessId = Int32.MaxValue, LocalEndPoint = "127.0.0.1:5000", DisplayId = 1 };
            var permissionManager = new PermissionManager<User>();
            permissionManager.Login(new Mtf.Permissions.Models.User<User> { Username = "test", Tag = new User() });
            var options = Substitute.For<IGeneralOptionsRepository>();
            options.SelectAll().Returns(new ReadOnlyCollection<GeneralOption>(new List<GeneralOption>()));
            var view = Substitute.For<IControlCenterView>();
            var presenter = new ControlCenterPresenter(new ControlCenterPresenterDependencies(Substitute.For<IGridRepository>(), Substitute.For<IGridCameraRepository>(),
                Substitute.For<ISequenceGridsRepository>(), options, Substitute.For<IDisplayRepository>(), Substitute.For<ITemplateRepository>(),
                Substitute.For<ITemplateProcessRepository>(), Substitute.For<ISequenceRepository>(), Substitute.For<ICameraRepository>(), Substitute.For<IAgentRepository>(),
                permissionManager, Substitute.For<IDisplayManager>(), new FormFactory(Substitute.For<IServiceProvider>()), NullLogger<ControlCenter>.Instance));
            presenter.SetView(view);

            // No display is allowed in the options of this test, so no window is opened, but it gets that far.
            Assert.That(presenter.StartCameraApp(new Camera { Id = 1, CameraName = "Kamera" }), Is.False);
            view.Received(1).ShowError(Arg.Any<string>(), Arg.Any<string>());
        }

        [Test]
        public void ItCanBeClosed()
        {
            ControlCenterPresenter.CloseFullScreenCamera(stoppedWindow, new CameraProcessInfo { ProcessId = Int32.MaxValue });
        }

        [Test]
        public void ASequenceCanBeClosed()
        {
            Globals.SequenceProcesses[Key] = new SequenceProcessInfo { SequenceSocket = stoppedWindow };

            ControlCenterPresenter.CloseSequence(Key);

            Assert.That(Globals.SequenceProcesses, Is.Empty);
        }
    }
}
