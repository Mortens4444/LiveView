using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.Enums;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Presenters;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.LanguageService;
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
using System.Reflection;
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
        private const int TimeoutInMs = 20000;

        private static readonly string[] WebServerAddresses = { "https://10.0.0.1:7125/mobile/", "https://10.0.0.2:7125/mobile/" };

        private TcpListener listener;
        private TcpClient agent;
        private Socket agentSocket;
        private readonly List<Control> controls = new List<Control>();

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
            Globals.SequenceProcesses.Clear();
            Globals.CameraProcessInfo.Clear();
            Globals.Server?.Dispose();
            Globals.Server = null;
            Globals.IsServerStarted = false;
            WebServer.Program.Stop();
            LocalAgent.Program.Stop();
            controls.ForEach(control => control.Dispose());
            controls.Clear();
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
            localAgent.Start(CreateStartInfo(), () => true, NullLogger.Instance);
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
            generalOptionsRepository.When(options => options.Set(Setting.ScreenCamerasPassword, Arg.Any<string>())).Do(call => stored = call.ArgAt<string>(1));
            generalOptionsRepository.Get(Setting.ScreenCamerasPassword, Arg.Any<string>()).Returns(_ => stored);
            LocalAgentStarter.SetScreenCamerasPassword(generalOptionsRepository, "the old password");

            var node = new TreeNode { Tag = LocalAgent.Program };
            var presenter = CreatePresenter(generalOptionsRepository, permitted, node, out var view);
            view.ShowInput(Arg.Any<string>(), Arg.Any<string>(), "the old password").Returns(answer);

            presenter.ChangeButtonStates(node);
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

        [Test]
        public void TheLinesOfTheWebServerAreAboutTheWebServer()
        {
            var webServer = new CompanionProgram("test");
            var notStarted = ServerAndCameraManagementPresenter.CreateWebServerTreeNodes(webServer, WebServerAddresses).Single();
            webServer.Start(CreateStartInfo(), () => true, NullLogger.Instance);
            var running = ServerAndCameraManagementPresenter.CreateWebServerTreeNodes(webServer, WebServerAddresses);
            webServer.Stop();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(notStarted.Tag, Is.SameAs(webServer));
                Assert.That(GetTexts(running), Is.EqualTo(WebServerAddresses));
                Assert.That(running.Select(node => node.Tag), Is.All.SameAs(webServer));
            }
        }

        [Test]
        public void TheProgramsConnectedToLiveViewAreShownWithItsPort()
        {
            Globals.Server = new Mtf.Network.Server(listenerPort: 0);
            Globals.Server.Start();
            Globals.IsServerStarted = true;
            Globals.SequenceProcesses["10.0.0.1:1001"] = new SequenceProcessInfo { SequenceId = 3, ProcessId = 100 };
            Globals.SequenceProcesses["10.0.0.1:1002"] = new SequenceProcessInfo { SequenceId = 4, ProcessId = 101 };
            Globals.CameraProcessInfo[agentSocket] = new CameraProcessInfo { LocalEndPoint = "10.0.0.1:1003", CameraId = 12, ProcessId = 102 };
            Globals.CameraProcessInfo[agent.Client] = new CameraProcessInfo { LocalEndPoint = "10.0.0.1:1004", ServerIp = "10.0.0.2", VideoCaptureSource = "webcam", ProcessId = 103 };
            var presenter = CreatePresenter(Substitute.For<IGeneralOptionsRepository>(), true, new TreeNode(), out _);

            var nodes = presenter.CreateLiveViewServerTreeNodes();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(nodes[0].Text, Does.StartWith($"{Lng.Elem("Port")}: {((IPEndPoint)Globals.Server.Socket.LocalEndPoint).Port} ("));
                Assert.That(GetTexts(nodes.Skip(1)), Is.EqualTo(new[]
                {
                    $"{Lng.Elem("Sequence")}: Night (10.0.0.1:1001)",
                    $"{Lng.Elem("Sequence")}: 4 (10.0.0.1:1002)",
                    $"{Lng.Elem("Camera")}: Gate (10.0.0.1:1003)",
                    $"{Lng.Elem("Camera")}: webcam (10.0.0.2) (10.0.0.1:1004)"
                }));
                Assert.That(nodes[1].ToolTipText, Is.EqualTo($"{Lng.Elem("Process ID")}: 100"));
            }
        }

        [Test]
        public void TheOpenVncClientsAreListed()
        {
            // Without its constructor: that would connect.
            var window = (VncClientForm)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(VncClientForm));
            GC.SuppressFinalize(window);
            Globals.VncClients[window] = "192.168.0.20:5900";
            try
            {
                var node = ServerAndCameraManagementPresenter.CreateVncClientTreeNodes().Single();

                Assert.That((node.Text, node.ImageIndex, node.SelectedImageIndex), Is.EqualTo(("192.168.0.20:5900", 12, 12)));
            }
            finally
            {
                Globals.VncClients.TryRemove(window, out _);
            }

            Assert.That(ServerAndCameraManagementPresenter.CreateVncClientTreeNodes(), Is.Empty);
        }

        [Test]
        public void TheReasonIsShownWhenNothingCanConnectToLiveView()
        {
            var presenter = CreatePresenter(Substitute.For<IGeneralOptionsRepository>(), true, new TreeNode(), out _);

            var node = presenter.CreateLiveViewServerTreeNodes().Single();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(node.Text, Is.EqualTo("Not running"));
                Assert.That(node.ToolTipText, Does.Contain("port is in use"));
            }
        }

        [TestCaseSource(nameof(Programs))]
        public void TheButtonsFollowTheStateOfTheSelectedProgram(CompanionProgram program)
        {
            var node = new TreeNode { Tag = program };
            var presenter = CreatePresenter(Substitute.For<IGeneralOptionsRepository>(), true, node, out var view);

            presenter.ChangeButtonStates(node);
            Assert.That(GetButtonStates(view), Is.EqualTo(new[] { true, false, false }), "it has not been started");

            program.Start(CreateStartInfo(), () => false, NullLogger.Instance);
            presenter.ChangeButtonStates(node);
            Assert.That(GetButtonStates(view), Is.EqualTo(new[] { false, true, true }), "it is starting");

            presenter.StopProgram();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(program.State, Is.EqualTo(CompanionProgramState.NotStarted));
                Assert.That(GetButtonStates(view), Is.EqualTo(new[] { true, false, false }), "it has been stopped");
            }

            program.Fail("the reason");
            presenter.ChangeButtonStates(node);
            Assert.That(GetButtonStates(view), Is.EqualTo(new[] { true, false, false }), "it has failed");

            presenter.ChangeButtonStates(new TreeNode());
            Assert.That(GetButtonStates(view), Is.All.False, "another node is selected");
        }

        [TestCaseSource(nameof(Programs))]
        public void OnlyWhoMayChangeTheGeneralOptionsCanStartAndStopAProgram(CompanionProgram program)
        {
            var node = new TreeNode { Tag = program };
            var presenter = CreatePresenter(Substitute.For<IGeneralOptionsRepository>(), false, node, out var view);
            program.Start(CreateStartInfo(), () => true, NullLogger.Instance);

            presenter.ChangeButtonStates(node);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetButtonStates(view), Is.All.False);
                Assert.That(presenter.StartProgram, Throws.TypeOf<UnauthorizedAccessException>());
                Assert.That(presenter.StopProgram, Throws.TypeOf<UnauthorizedAccessException>());
                Assert.That(presenter.RestartProgram, Throws.TypeOf<UnauthorizedAccessException>());
                Assert.That(program.State, Is.EqualTo(CompanionProgramState.Running));
            }
        }

        /// <summary>Neither of them can run in the tests: the server of LiveView does not run, and the web server is not next to the tests.</summary>
        [TestCaseSource(nameof(Programs))]
        public void TheUserIsToldWhyAProgramCannotBeStarted(CompanionProgram program)
        {
            var node = new TreeNode { Tag = program };
            var presenter = CreatePresenter(Substitute.For<IGeneralOptionsRepository>(), true, node, out var view);

            presenter.StartProgram();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(program.State, Is.EqualTo(CompanionProgramState.Failed));
                Assert.That(program.Error, Is.Not.Empty);
                view.Received(1).ShowError(Arg.Any<string>(), program.Error);
            }

            program.Start(CreateStartInfo(), () => true, NullLogger.Instance);
            var process = GetProcess(program);
            presenter.RestartProgram();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => process.HasExited, Is.True.After(TimeoutInMs, 50), "the old one is stopped first");
                Assert.That(program.State, Is.EqualTo(CompanionProgramState.Failed), "it was started again");
                view.Received(2).ShowError(Arg.Any<string>(), program.Error);
            }
        }

        private static IEnumerable<TestCaseData> Programs()
        {
            yield return new TestCaseData(WebServer.Program).SetArgDisplayNames("web server");
            yield return new TestCaseData(LocalAgent.Program).SetArgDisplayNames("agent");
        }

        /// <summary>A program without a window, it runs until it is stopped.</summary>
        private static ProcessStartInfo CreateStartInfo()
        {
            return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ping.exe"), "-n 60 127.0.0.1") { CreateNoWindow = true, RedirectStandardError = true };
        }

        private static Process GetProcess(CompanionProgram program)
        {
            var process = (Process)typeof(CompanionProgram).GetField("current", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(program);
            return Process.GetProcessById(process.Id);
        }

        /// <summary>Start, Stop, Restart.</summary>
        private static bool[] GetButtonStates(IServerAndCameraManagementView view)
        {
            return new[] { view.BtnStart.Enabled, view.BtnStop.Enabled, view.BtnRestart.Enabled };
        }

        private ServerAndCameraManagementPresenter CreatePresenter(IGeneralOptionsRepository generalOptionsRepository, bool permitted, TreeNode selectedNode, out IServerAndCameraManagementView view)
        {
            var permissionManager = new PermissionManager<User>();
            permissionManager.Login(new Mtf.Permissions.Models.User<User>
            {
                Username = "test",
                IndividualPermissions = new List<Permission>
                {
                    new Permission { PermissionGroup = typeof(SettingsManagementPermissions), PermissionValue = (long)SettingsManagementPermissions.UpdateStatic, IsAllowed = permitted }
                }
            });

            var treeView = new TreeView();
            controls.Add(treeView);
            treeView.Nodes.Add(selectedNode);
            foreach (var name in new[] { "Servers", "DBServers", "Agents", "WebServer", "LiveViewServer" })
            {
                treeView.Nodes.Add(name, name);
            }
            treeView.SelectedNode = selectedNode;
            view = Substitute.For<IServerAndCameraManagementView>();
            view.ServersAndCameras.Returns(treeView);
            view.GetSelectedItem(treeView).Returns(selectedNode);
            foreach (var property in typeof(IServerAndCameraManagementView).GetProperties().Where(property => property.PropertyType == typeof(Button)))
            {
                var button = new Button();
                controls.Add(button);
                property.GetValue(view).Returns(button);
            }

            generalOptionsRepository.SelectAll().Returns(new ReadOnlyCollection<GeneralOption>(new List<GeneralOption>()));
            var videoServerRepository = Substitute.For<IVideoServerRepository>();
            videoServerRepository.SelectAll().Returns(new ReadOnlyCollection<VideoServer>(new List<VideoServer>()));
            var cameraRepository = Substitute.For<ICameraRepository>();
            cameraRepository.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera>()));
            cameraRepository.Select(12).Returns(new Camera { Id = 12, CameraName = "Gate" });
            var sequenceRepository = Substitute.For<ISequenceRepository>();
            sequenceRepository.Select(3).Returns(new Database.Models.Sequence { Id = 3, Name = "Night" });
            var databaseServerRepository = Substitute.For<IDatabaseServerRepository>();
            databaseServerRepository.SelectAll().Returns(new ReadOnlyCollection<DatabaseServer>(new List<DatabaseServer>()));
            var presenter = new ServerAndCameraManagementPresenter(new ServerAndCameraManagementPresenterDependencies(null, permissionManager, generalOptionsRepository,
                databaseServerRepository, videoServerRepository, cameraRepository, sequenceRepository, Substitute.For<ILogger<ServerAndCameraManagement>>()));
            presenter.SetView(view);
            return presenter;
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
