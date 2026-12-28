using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Presenters;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Windows.Forms;
using Permission = Mtf.Permissions.Models.Permission;

namespace LiveView.Tests.Presenters
{
    /// <summary>The agents and the web server in the tree of the server and camera management.</summary>
    [TestFixture]
    [NonParallelizable]
    [Apartment(ApartmentState.STA)]
    public class AvailabilityTests
    {
        private static readonly string[] WebServerAddresses = { "https://10.0.0.1:7125/mobile/", "https://10.0.0.2:7125/mobile/" };

        private TcpListener listener;
        private TcpClient agent;
        private Socket agentSocket;

        [SetUp]
        public void SetUp()
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            agent = new TcpClient(AddressFamily.InterNetwork);
            agent.Connect((IPEndPoint)listener.LocalEndpoint);
            agentSocket = listener.AcceptSocket();
        }

        [TearDown]
        public void TearDown()
        {
            Globals.Agents.Clear();
            Globals.AgentInfos.Clear();
            Globals.VideoCaptureSources.Clear();
            agentSocket.Dispose();
            agent.Dispose();
            listener.Dispose();
        }

        [Test]
        public void AnAgentIsShownWithItsNameItsWebcamsItsScreensAndItsVncServer()
        {
            var endPoint = agent.Client.LocalEndPoint.ToString();
            Globals.AgentInfos[endPoint] = new AgentInfo { HostName = "OFFICE", VncServerPort = 5900, ScreenAddresses = new[] { "http://OFFICE:4447/screen/1" } };
            Globals.Agents[endPoint] = agentSocket;
            Globals.VideoCaptureSources[agentSocket] = new Dictionary<string, string> { ["0"] = "127.0.0.1:1000" };

            var node = GetAgents().Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(node.Text, Is.EqualTo($"OFFICE ({endPoint})"));
                Assert.That(GetTexts(node.Nodes.Cast<TreeNode>()), Is.EqualTo(new[] { "0", "http://OFFICE:4447/screen/1", "VNC: 127.0.0.1:5900" }));
            }

            Globals.RemoveAgent(endPoint);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetAgents(), Is.Empty);
                Assert.That(Globals.AgentInfos, Is.Empty);
            }
        }

        [Test]
        public void APhoneHasNoVncServer()
        {
            var endPoint = agent.Client.LocalEndPoint.ToString();
            Globals.AgentInfos[endPoint] = new AgentInfo { HostName = "localhost" };
            Globals.Agents[endPoint] = agentSocket;
            Globals.VideoCaptureSources[agentSocket] = new Dictionary<string, string>();

            Assert.That(GetAgents().Single().Nodes, Is.Empty);
        }

        [Test]
        public void ThePasswordOfTheScreenCamerasCanBeSetOnlyForTheAgentThatLiveViewStarted()
        {
            var endPoint = agent.Client.LocalEndPoint.ToString();
            Globals.AgentInfos[endPoint] = new AgentInfo { HostName = Dns.GetHostName(), VncServerPort = 5900 };
            Globals.Agents[endPoint] = agentSocket;
            Globals.VideoCaptureSources[agentSocket] = new Dictionary<string, string>();
            var localAgent = new CompanionProgram("test");

            var startedByHand = ServerAndCameraManagementPresenter.CreateAgentTreeNodes(localAgent).Single();
            localAgent.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 60 127.0.0.1") { CreateNoWindow = true, RedirectStandardError = true }, () => true, NullLogger.Instance);
            var startedByLiveView = ServerAndCameraManagementPresenter.CreateAgentTreeNodes(localAgent).Single();
            localAgent.Stop();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(startedByHand.Tag, Is.Null);
                Assert.That(startedByLiveView.Tag, Is.SameAs(localAgent));
                Assert.That(startedByLiveView.Nodes["ScreenCameras"].Tag, Is.SameAs(localAgent), "the agent sent no addresses");
            }
        }

        [Test]
        public void ThePasswordOfTheScreenCamerasIsStored()
        {
            var stored = String.Empty;
            var generalOptionsRepository = Substitute.For<IGeneralOptionsRepository>();
            generalOptionsRepository.When(options => options.Set(Setting.ScreenCamerasPassword, Arg.Any<string>())).Do(call => stored = call.ArgAt<string>(1));
            generalOptionsRepository.Get(Setting.ScreenCamerasPassword, Arg.Any<string>()).Returns(_ => stored);

            Assert.That(LocalAgentStarter.GetScreenCamerasPassword(generalOptionsRepository), Is.Empty);
            LocalAgentStarter.SetScreenCamerasPassword(generalOptionsRepository, "secret password");
            Assert.That(LocalAgentStarter.GetScreenCamerasPassword(generalOptionsRepository), Is.EqualTo("secret password"));
            LocalAgentStarter.SetScreenCamerasPassword(generalOptionsRepository, String.Empty);
            Assert.That(stored, Is.Empty);
        }

        [TestCase("a new password", true, "a new password")]
        [TestCase("  a new password ", true, "a new password")]
        [TestCase("", true, "")]
        [TestCase("short", true, "the old password")]
        [TestCase("longer than the 32 characters that fit", true, "the old password")]
        [TestCase(null, true, "the old password")]
        [TestCase("a new password", false, "the old password")]
        public void TheModifyButtonChangesThePasswordOfTheScreenCameras(string answer, bool permitted, string expected)
        {
            var stored = String.Empty;
            var generalOptionsRepository = Substitute.For<IGeneralOptionsRepository>();
            generalOptionsRepository.SelectAll().Returns(new ReadOnlyCollection<GeneralOption>(new List<GeneralOption>()));
            generalOptionsRepository.When(options => options.Set(Setting.ScreenCamerasPassword, Arg.Any<string>())).Do(call => stored = call.ArgAt<string>(1));
            generalOptionsRepository.Get(Setting.ScreenCamerasPassword, Arg.Any<string>()).Returns(_ => stored);
            LocalAgentStarter.SetScreenCamerasPassword(generalOptionsRepository, "the old password");

            var permissionManager = new PermissionManager<User>();
            permissionManager.Login(new Mtf.Permissions.Models.User<User>
            {
                Username = "test",
                IndividualPermissions = new List<Permission>
                {
                    new Permission { PermissionGroup = typeof(SettingsManagementPermissions), PermissionValue = (long)SettingsManagementPermissions.UpdateStatic, IsAllowed = permitted }
                }
            });
            using var treeView = new TreeView();
            var buttons = new List<Button>();
            var view = Substitute.For<IServerAndCameraManagementView>();
            view.ServersAndCameras.Returns(treeView);
            view.GetSelectedItem(treeView).Returns(new TreeNode { Tag = LocalAgent.Program });
            view.ShowInput(Arg.Any<string>(), Arg.Any<string>(), "the old password").Returns(answer);
            foreach (var property in typeof(IServerAndCameraManagementView).GetProperties().Where(property => property.PropertyType == typeof(Button)))
            {
                var button = new Button();
                buttons.Add(button);
                property.GetValue(view).Returns(button);
            }
            var videoServerRepository = Substitute.For<IVideoServerRepository>();
            videoServerRepository.SelectAll().Returns(new ReadOnlyCollection<VideoServer>(new List<VideoServer>()));
            var cameraRepository = Substitute.For<ICameraRepository>();
            cameraRepository.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera>()));
            var databaseServerRepository = Substitute.For<IDatabaseServerRepository>();
            databaseServerRepository.SelectAll().Returns(new ReadOnlyCollection<DatabaseServer>(new List<DatabaseServer>()));
            var presenter = new ServerAndCameraManagementPresenter(new ServerAndCameraManagementPresenterDependencies(null, permissionManager, generalOptionsRepository,
                databaseServerRepository, videoServerRepository, cameraRepository, Substitute.For<ILogger<ServerAndCameraManagement>>()));
            presenter.SetView(view);

            presenter.ChangeButtonStates(new TreeNode { Tag = LocalAgent.Program });
            Assert.That(view.BtnModify.Enabled, Is.EqualTo(permitted));
            if (permitted)
            {
                presenter.Modify();
            }
            else
            {
                Assert.That(presenter.Modify, Throws.TypeOf<UnauthorizedAccessException>());
            }

            Assert.That(LocalAgentStarter.GetScreenCamerasPassword(generalOptionsRepository), Is.EqualTo(expected));
            buttons.ForEach(button => button.Dispose());
        }

        [Test]
        public void TheReasonIsShownWhenTheAgentOfThisComputerDoesNotRun()
        {
            var localAgent = new CompanionProgram("test");
            localAgent.Fail("the reason");

            var node = ServerAndCameraManagementPresenter.CreateAgentTreeNodes(localAgent).Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(node.Text, Is.EqualTo("Agent of this computer: Not running"));
                Assert.That(node.ToolTipText, Is.EqualTo("the reason"));
            }
        }

        [Test]
        public void TheWebServerHasNoAddressWhileItDoesNotRun()
        {
            var webServer = new CompanionProgram("test");

            var notStarted = ServerAndCameraManagementPresenter.CreateWebServerTreeNodes(webServer, WebServerAddresses).Single();
            webServer.Fail(new string('x', 5000));
            var failed = ServerAndCameraManagementPresenter.CreateWebServerTreeNodes(webServer, WebServerAddresses).Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notStarted.Text, Is.EqualTo("Not running"));
                Assert.That(notStarted.ToolTipText, Does.Contain("general options"));
                Assert.That(failed.Text, Is.EqualTo("Not running"));
                Assert.That(failed.ToolTipText, Has.Length.LessThan(600), "Windows shows no longer tooltip");
            }
        }

        /// <summary>The agents of the other computers. The one of this computer is turned off, it is the first node.</summary>
        private static IEnumerable<TreeNode> GetAgents()
        {
            var nodes = ServerAndCameraManagementPresenter.CreateAgentTreeNodes(new CompanionProgram("test"));
            Assert.That(nodes[0].Text, Is.EqualTo("Agent of this computer: Not running"));
            return nodes.Skip(1);
        }

        private static IEnumerable<string> GetTexts(IEnumerable<TreeNode> nodes) => nodes.Select(node => node.Text);
    }
}
