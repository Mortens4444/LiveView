using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.CustomEventArgs;
using LiveView.Core.Enums;
using LiveView.Core.Services;
using LiveView.Core.Services.Net;
using LiveView.Dto;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Services;
using LiveView.Services.VideoServer;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using Mtf.LanguageService;
using Mtf.MessageBoxes.Enums;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows.Forms;
using VideoServer = Database.Models.VideoServer;

namespace LiveView.Presenters
{
    public class ServerAndCameraManagementPresenter : BasePresenter
    {
        private IServerAndCameraManagementView view;
        private readonly IVideoServerRepository videoServerRepository;
        private readonly IDatabaseServerRepository databaseServerRepository;
        private readonly ICameraRepository cameraRepository;
        private readonly ILogger<ServerAndCameraManagement> logger;
        private readonly PermissionManager<User> permissionManager;

        private const int ServerIconIndex = 1;
        private const int CameraIconIndex = 2;
        private const int UpdateServerIconIndex = 3;
        private const int UpdateCameraIconIndex = 4;
        private const int DeleteServerIconIndex = 5;
        private const int DeleteCameraIconIndex = 6;
        private const int DatabaseServerIconIndex = 7;
        private const int AgentIconIndex = 8;

        private const int MaxToolTipLength = 500;
        private const string AgentOfThisComputer = "Agent of this computer";

        public ServerAndCameraManagementPresenter(ServerAndCameraManagementPresenterDependencies dependencies)
            : base(dependencies)
        {
            videoServerRepository = dependencies.VideoServerRepository;
            databaseServerRepository = dependencies.DatabaseServerRepository;
            cameraRepository = dependencies.CameraRepository;
            logger = dependencies.Logger;
            permissionManager = dependencies.PermissionManager;
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IServerAndCameraManagementView;
        }

        public void CreateNewCameraForm()
        {
            var node = view.GetSelectedItem(view.ServersAndCameras);
            if (node?.Tag is VideoServer server)
            {
                ShowDialog<AddCameras>(server);
            }
            else
            {
                ShowDialog<AddCameras>();
            }
            Load();
        }

        public void Modify()
        {
            var node = view.GetSelectedItem(view.ServersAndCameras);
            if (node != null)
            {
                if (node.Tag is VideoServer server)
                {
                    if (permissionManager.HasPermission(ServerManagementPermissions.Update) == AccessResult.Allowed)
                    {
                        if (ShowDialog<AddVideoServer>(server))
                        {
                            logger.LogInfo(ServerManagementPermissions.Update, "Video server '{0}' has been modified.", server);
                        }
                    }
                    else
                    {
                        var message = Lng.FormattedElem("User '{0}' has no permission to modify video server.", args: permissionManager.CurrentUser);
                        logger.LogError(message);
                        throw new UnauthorizedAccessException(message);
                    }
                }
                else if (node.Tag is Camera camera)
                {
                    if (permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed)
                    {
                        if (ShowDialog<CameraProperties>(camera))
                        {
                            logger.LogInfo(CameraManagementPermissions.Update, "Camera '{0}' has been modified.", camera);
                        }
                    }
                    else
                    {
                        var message = Lng.FormattedElem("User '{0}' has no permission to modify camera.", args: permissionManager.CurrentUser);
                        logger.LogError(message);
                        throw new UnauthorizedAccessException(message);
                    }
                }
                else if (node.Tag is DatabaseServer databaseServer)
                {
                    if (permissionManager.HasPermission(DatabaseServerManagementPermissions.Update) == AccessResult.Allowed)
                    {
                        if (ShowDialog<AddDatabaseServer>(databaseServer))
                        {
                            logger.LogInfo(DatabaseServerManagementPermissions.Update, "Database server '{0}' has been modified.", databaseServer);
                        }
                    }
                    else
                    {
                        var message = Lng.FormattedElem("User '{0}' has no permission to modify database server.", args: permissionManager.CurrentUser);
                        logger.LogError(message);
                        throw new UnauthorizedAccessException(message);
                    }
                }
                else if (node.Tag == LocalAgent.Program)
                {
                    ChangeScreenCamerasPassword();
                }
                Load();
            }
        }

        /// <summary>The password of the screen cameras of the agent of this computer: they are off without one.</summary>
        private void ChangeScreenCamerasPassword()
        {
            if (permissionManager.HasPermission(SettingsManagementPermissions.UpdateStatic) != AccessResult.Allowed)
            {
                var message = Lng.FormattedElem("User '{0}' has no permission to modify the agent.", args: permissionManager.CurrentUser);
                logger.LogError(message);
                throw new UnauthorizedAccessException(message);
            }

            // Not with the method of the base class: it would translate the password.
            var password = view.ShowInput(Lng.Elem(AgentOfThisComputer),
                Lng.Elem("The password of the screen cameras (their user name is screen). When it is empty, the one in the configuration file of the agent is used, and the screens are not shared if there is none."),
                LocalAgentStarter.GetScreenCamerasPassword(generalOptionsRepository))?.Trim();
            if (password == null)
            {
                return;
            }

            if (password.Length > 0 && (password.Length < CameraStreamPassword.MinLength || password.Length > LocalAgentStarter.MaxScreenCamerasPasswordLength))
            {
                ShowError($"The password of the screen cameras must be {CameraStreamPassword.MinLength}-{LocalAgentStarter.MaxScreenCamerasPasswordLength} characters long.");
                return;
            }

            LocalAgentStarter.SetScreenCamerasPassword(generalOptionsRepository, password);
            logger.LogInfo(SettingsManagementPermissions.UpdateStatic, "The password of the screen cameras has been changed.");
            LocalAgentStarter.Restart(generalOptionsRepository, logger);
        }

        public void Remove()
        {
            var node = view.GetSelectedItem(view.ServersAndCameras);
            if (node != null)
            {
                if (node.Tag is VideoServer server)
                {
                    // The cameras are deleted with their video server.
                    if (!CanBeDeleted(cameraRepository.SelectWhere(new { VideoServerId = server.Id })))
                    {
                        return;
                    }

                    if (!ShowConfirm("Are you sure you want to delete this server?", Decide.No))
                    {
                        return;
                    }

                    if (permissionManager.HasPermission(ServerManagementPermissions.Delete) == AccessResult.Allowed)
                    {
                        videoServerRepository.Delete(server.Id);
                        logger.LogInfo(ServerManagementPermissions.Delete, "Video server '{0}' has been deleted.", server);
                    }
                    else
                    {
                        var message = Lng.FormattedElem("User '{0}' has no permission to delete video server.", args: permissionManager.CurrentUser);
                        logger.LogError(message);
                        throw new UnauthorizedAccessException(message);
                    }
                }
                else if (node.Tag is Camera camera)
                {
                    if (!CanBeDeleted(new[] { camera }))
                    {
                        return;
                    }

                    if (!ShowConfirm("Are you sure you want to delete this camera?", Decide.No))
                    {
                        return;
                    }

                    if (permissionManager.HasPermission(CameraManagementPermissions.Delete) == AccessResult.Allowed)
                    {
                        cameraRepository.Delete(camera.Id);
                        logger.LogInfo(CameraManagementPermissions.Delete, "Camera '{0}' has been deleted.", camera);
                    }
                    else
                    {
                        var message = Lng.FormattedElem("User '{0}' has no permission to delete camera.", args: permissionManager.CurrentUser);
                        logger.LogError(message);
                        throw new UnauthorizedAccessException(message);
                    }
                }
                else if (node.Tag is DatabaseServer databaseServer)
                {
                    if (!ShowConfirm("Are you sure you want to delete this database server?", Decide.No))
                    {
                        return;
                    }

                    if (permissionManager.HasPermission(DatabaseServerManagementPermissions.Delete) == AccessResult.Allowed)
                    {
                        databaseServerRepository.Delete(databaseServer.Id);
                        logger.LogInfo(DatabaseServerManagementPermissions.Delete, "Database server '{0}' has been deleted.", databaseServer);
                    }
                    else
                    {
                        var message = Lng.FormattedElem("User '{0}' has no permission to delete database server.", args: permissionManager.CurrentUser);
                        logger.LogError(message);
                        throw new UnauthorizedAccessException(message);
                    }
                }
                else
                {
                    ShowError("No item has been selected.");
                }
                Load();
            }
        }

        private bool CanBeDeleted(IEnumerable<Camera> cameras)
        {
            var obstacle = CameraDeletion.GetObstacle(cameraRepository, cameras);
            if (obstacle == null)
            {
                return true;
            }

            logger.LogWarning(obstacle);
            ShowError(obstacle);
            return false;
        }

        public async Task SynchronizeAsync()
        {
            if (permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed)
            {
                var syncMode = view.GetSynchronizationMode();

                if (view.ServersAndCameras.SelectedNode?.Tag is VideoServer videoServer)
                {
                    var camerasInDatabase = cameraRepository.SelectWhere(new { VideoServerId = videoServer.Id });
                    var connectionTimeout = generalOptionsRepository.Get(Setting.MaximumTimeToWaitForAVideoServerIs, 500);
                    var connectionResult = await VideoServerConnector.ConnectAsync(view.GetSelf<IVideoServerView>(), videoServer, connectionTimeout);
                    if (connectionResult.ErrorCode == VideoServerErrorHandler.Success)
                    {
                        foreach (var camera in connectionResult.Cameras)
                        {
                            switch (syncMode)
                            {
                                case SynchronizationMode.Guid:
                                    var actualCamera = camerasInDatabase.FirstOrDefault(cameraInDatabase => cameraInDatabase.Guid == camera.Guid);
                                    if (actualCamera != null)
                                    {
                                        actualCamera.CameraName = camera.Name;
                                        actualCamera.RecorderIndex = camera.Index;
                                        cameraRepository.Update(actualCamera);
                                        logger.LogInfo(CameraManagementPermissions.Update, "Camera '{0}' synchronized by GUID.", actualCamera);
                                    }
                                    break;
                                case SynchronizationMode.RecorderIndex:
                                    var actualCamera2 = camerasInDatabase.FirstOrDefault(cameraInDatabase => cameraInDatabase.RecorderIndex == camera.Index);
                                    if (actualCamera2 != null)
                                    {
                                        actualCamera2.CameraName = camera.Name;
                                        actualCamera2.Guid = camera.Guid;
                                        cameraRepository.Update(actualCamera2);
                                        logger.LogInfo(CameraManagementPermissions.Update, "Camera '{0}' synchronized by recorder index.", actualCamera2);
                                    }
                                    break;
                                case SynchronizationMode.CameraName:
                                    var actualCamera3 = camerasInDatabase.FirstOrDefault(cameraInDatabase => cameraInDatabase.CameraName == camera.Name);
                                    if (actualCamera3 != null)
                                    {
                                        actualCamera3.RecorderIndex = camera.Index;
                                        actualCamera3.Guid = camera.Guid;
                                        cameraRepository.Update(actualCamera3);
                                        logger.LogInfo(CameraManagementPermissions.Update, "Camera '{0}' synchronized by camera name.", actualCamera3);
                                    }
                                    break;
                                default:
                                    throw new NotSupportedException($"SynchronizationMode '{syncMode}' is not supported yet.");
                            }
                        }
                    }
                    else
                    {
                        ShowError("Connection failed", VideoServerErrorHandler.GetMessage(connectionResult.ErrorCode));
                    }
                    Load();
                }
            }
            else
            {
                var message = Lng.FormattedElem("User '{0}' has no permission to synchronize cameras.", args: permissionManager.CurrentUser);
                logger.LogError(message);
                throw new UnauthorizedAccessException(message);
            }
        }

        public override void Load()
        {
            var videoServers = videoServerRepository.SelectAll();
            var cameras = cameraRepository.SelectAll();
            var videoServerTreeNodes = CreateServerAndCamerasTreeNodes(videoServers, cameras);

            var dbServers = databaseServerRepository.SelectAll();
            var dbServerTreeNodes = CreateDatabaseTreeNodes(dbServers);
            dbServerTreeNodes.Insert(0, CreateOwnDatabaseTreeNode());

            TreeViewState.KeepWhile(view.ServersAndCameras, () =>
            {
                AddNodes("Servers", videoServerTreeNodes);
                AddNodes("DBServers", dbServerTreeNodes);
                AddAvailabilityNodes();
            });

            // The tree selects another node without an AfterSelect event when the selected one has been deleted.
            ChangeButtonStates(view.ServersAndCameras.SelectedNode);
        }

        /// <summary>Keeps the agents and the web server up to date: they may start and stop while the window is open.</summary>
        public void FollowAvailability()
        {
            var form = view.GetSelf();

            // The changes come from other threads, which must not wait for the window.
            void Refresh()
            {
                try
                {
                    if (form.IsHandleCreated)
                    {
                        form.BeginInvoke(new Action(RefreshAvailability));
                    }
                }
                catch (InvalidOperationException)
                {
                    // The window has been closed meanwhile.
                }
            }

            void VideoCaptureSources_Changed(object sender, DictionaryChangedEventArgs<Socket, Dictionary<string, string>> e) => Refresh();
            void Program_StateChanged(object sender, EventArgs e) => Refresh();

            Globals.VideoCaptureSources.Changed += VideoCaptureSources_Changed;
            LocalAgent.Program.StateChanged += Program_StateChanged;
            WebServer.Program.StateChanged += Program_StateChanged;
            form.Disposed += (sender, e) =>
            {
                Globals.VideoCaptureSources.Changed -= VideoCaptureSources_Changed;
                LocalAgent.Program.StateChanged -= Program_StateChanged;
                WebServer.Program.StateChanged -= Program_StateChanged;
            };
        }

        private void RefreshAvailability()
        {
            if (view.ServersAndCameras.IsDisposed)
            {
                return;
            }

            TreeViewState.KeepWhile(view.ServersAndCameras, AddAvailabilityNodes);
            ChangeButtonStates(view.ServersAndCameras.SelectedNode);
        }

        private void AddAvailabilityNodes()
        {
            AddNodes("Agents", CreateAgentTreeNodes(LocalAgent.Program));
            AddNodes("WebServer", CreateWebServerTreeNodes(WebServer.Program, WebServer.GetAddresses()));
        }

        /// <summary>The addresses of the web server while it runs, otherwise its state.</summary>
        public static List<TreeNode> CreateWebServerTreeNodes(CompanionProgram webServer, IEnumerable<string> addresses)
        {
            if (webServer.State != CompanionProgramState.Running)
            {
                return new List<TreeNode> { CreateStateTreeNode(webServer, String.Empty, ServerIconIndex) };
            }

            return addresses.Select(address => new TreeNode(address, ServerIconIndex, ServerIconIndex)
            {
                Name = address,
                ToolTipText = Lng.Elem("The page for phones, open it in the browser")
            }).ToList();
        }

        private static TreeNode CreateStateTreeNode(CompanionProgram program, string prefix, int iconIndex)
        {
            var state = program.State;
            var toolTip = state switch
            {
                CompanionProgramState.NotStarted => Lng.Elem("It starts with LiveView when it is turned on in the general options"),
                CompanionProgramState.Failed => program.Error,
                _ => String.Empty
            };
            return new TreeNode(prefix + Lng.Elem(state == CompanionProgramState.Starting ? "Starting..." : "Not running"), iconIndex, iconIndex)
            {
                Name = "State",
                ToolTipText = toolTip.Length > MaxToolTipLength ? $"{toolTip.Substring(0, MaxToolTipLength)}..." : toolTip
            };
        }

        /// <summary>The connected agents with what they share, and the agent of this computer when it should run but has not connected.</summary>
        public static List<TreeNode> CreateAgentTreeNodes(CompanionProgram localAgent)
        {
            var agentTreeNodes = new List<TreeNode>();

            // One that was not started by LiveView (e.g. by hand) is an agent like the ones of the other computers.
            if (localAgent.State != CompanionProgramState.Running && (localAgent.State != CompanionProgramState.NotStarted || !Globals.AgentInfos.Values.Any(LocalAgentStarter.IsOnThisComputer)))
            {
                var stateTreeNode = CreateStateTreeNode(localAgent, $"{Lng.Elem(AgentOfThisComputer)}: ", AgentIconIndex);
                stateTreeNode.Tag = localAgent;
                agentTreeNodes.Add(stateTreeNode);
            }

            foreach (var agent in Globals.VideoCaptureSources)
            {
                var endPoint = agent.Key.GetRemoteEndPointOrNull()?.ToString();
                if (endPoint == null)
                {
                    continue; // The agent has disconnected, it is removed soon.
                }

                var hostInfo = Globals.Agents.FirstOrDefault(registeredAgent => registeredAgent.Value == agent.Key).Key;
                AgentInfo agentInfo = null;
                if (hostInfo != null)
                {
                    Globals.AgentInfos.TryGetValue(hostInfo, out agentInfo);
                }

                var agentTreeNode = new TreeNode(String.IsNullOrEmpty(agentInfo?.HostName) ? endPoint : $"{agentInfo.HostName} ({endPoint})", AgentIconIndex, AgentIconIndex)
                {
                    Name = endPoint
                };
                foreach (var agentCamera in agent.Value)
                {
                    var cameraTreeNode = new TreeNode(agentCamera.Key, CameraIconIndex, CameraIconIndex)
                    {
                        Name = agentCamera.Key,
                        ToolTipText = agentCamera.Value
                    };
                    agentTreeNode.Nodes.Add(cameraTreeNode);
                }

                AddDesktopNodes(agentTreeNode, agentInfo, endPoint.GetIpAddressFromEndPoint());
                if (localAgent.State == CompanionProgramState.Running && LocalAgentStarter.IsOnThisComputer(agentInfo))
                {
                    agentTreeNode.Tag = localAgent;
                    agentTreeNode.ToolTipText = Lng.Elem("The Modify button sets the password of the screen cameras");
                    if (agentInfo.ScreenAddresses.Count == 0)
                    {
                        agentTreeNode.Nodes.Add(new TreeNode(Lng.Elem("Screen cameras: not available"), CameraIconIndex, CameraIconIndex)
                        {
                            Name = "ScreenCameras",
                            Tag = localAgent,
                            ToolTipText = Lng.Elem("They have no password (the Modify button sets it), or they could not be started (e.g. their port is in use, see the Log viewer)")
                        });
                    }
                }
                agentTreeNodes.Add(agentTreeNode);
            }
            return agentTreeNodes;
        }

        /// <summary>Where the desktop of the agent can be seen: its screen cameras and its VNC server.</summary>
        private static void AddDesktopNodes(TreeNode agentTreeNode, AgentInfo agentInfo, string ipAddress)
        {
            if (agentInfo == null)
            {
                return;
            }

            foreach (var screenAddress in agentInfo.ScreenAddresses)
            {
                agentTreeNode.Nodes.Add(new TreeNode(screenAddress, CameraIconIndex, CameraIconIndex)
                {
                    Name = screenAddress,
                    ToolTipText = $"{Lng.Elem("Username")}: {ScreenCameras.UserName}"
                });
            }

            if (agentInfo.VncServerPort > 0)
            {
                agentTreeNode.Nodes.Add(new TreeNode($"VNC: {ipAddress}:{agentInfo.VncServerPort}", ServerIconIndex, ServerIconIndex)
                {
                    Name = "VNC",
                    ToolTipText = Lng.Elem("The desktop of the agent, open it with the VNC client of LiveView")
                });
            }
        }

        /// <summary>
        /// The database this LiveView works with (LiveViewConnectionString), or its in-memory storage. Only shown: it is not a row of the database servers,
        /// so it cannot be modified or deleted here (its Tag is not a <see cref="DatabaseServer"/>).
        /// </summary>
        private static TreeNode CreateOwnDatabaseTreeNode()
        {
            string text;
            string toolTip;
            if (Database.Services.DatabaseInitializer.IsInMemoryStorage)
            {
                text = $"{Lng.Elem("In-memory storage")} ({Lng.Elem("the database of this LiveView")})";
                toolTip = Database.Services.DatabaseInitializer.InMemoryStorageFilePath;
            }
            else
            {
                var builder = new System.Data.Common.DbConnectionStringBuilder();
                try
                {
                    builder.ConnectionString = Database.Services.DatabaseInitializer.ConnectionString ?? String.Empty;
                }
                catch (ArgumentException)
                {
                    // An invalid connection string: LiveView could not have started with it, only its parts are missing here.
                }

                var server = GetConnectionStringValue(builder, "Data Source", "Server", "Address", "Addr", "Network Address") ?? Lng.Elem("unknown server");
                var database = GetConnectionStringValue(builder, "Initial Catalog", "Database");
                text = $"{server}{(database == null ? String.Empty : $" - {database}")} ({Lng.Elem("the database of this LiveView")})";
                toolTip = $"{Lng.Elem("Server")}: {server}, {Lng.Elem("database")}: {database ?? "-"}";
            }

            return new TreeNode(text, DatabaseServerIconIndex, DatabaseServerIconIndex)
            {
                Name = "OwnDatabase",
                ToolTipText = toolTip
            };
        }

        private static string GetConnectionStringValue(System.Data.Common.DbConnectionStringBuilder builder, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (builder.TryGetValue(key, out var value) && !String.IsNullOrWhiteSpace(value?.ToString()))
                {
                    return value.ToString().Trim();
                }
            }
            return null;
        }

        private static List<TreeNode> CreateDatabaseTreeNodes(ReadOnlyCollection<DatabaseServer> dbServers)
        {
            var dbServerTreeNodes = new List<TreeNode>();
            foreach (var dbServer in dbServers)
            {
                var dbServerTreeNode = new TreeNode(dbServer.Hostname, DatabaseServerIconIndex, DatabaseServerIconIndex)
                {
                    Name = dbServer.Id.ToString(),
                    Tag = dbServer,
                    ToolTipText = dbServer.IpAddress
                };

                dbServerTreeNodes.Add(dbServerTreeNode);
            }

            return dbServerTreeNodes;
        }

        private static List<TreeNode> CreateServerAndCamerasTreeNodes(ReadOnlyCollection<VideoServer> videoServers, ReadOnlyCollection<Camera> cameras)
        {
            var videoServerTreeNodes = new List<TreeNode>();
            foreach (var videoServer in videoServers)
            {
                var serverTreeNode = new TreeNode(videoServer.Hostname, ServerIconIndex, ServerIconIndex)
                {
                    Name = videoServer.Id.ToString(),
                    Tag = videoServer,
                    ToolTipText = videoServer.IpAddress
                };

                var videoServerCameras = cameras.Where(camera => camera.VideoServerId == videoServer.Id);
                foreach (var videoServerCamera in videoServerCameras)
                {
                    var cameraTreeNode = new TreeNode(videoServerCamera.CameraName, CameraIconIndex, CameraIconIndex)
                    {
                        Name = videoServerCamera.Guid,
                        Tag = videoServerCamera,
                        ToolTipText = videoServerCamera.Guid
                    };
                    serverTreeNode.Nodes.Add(cameraTreeNode);
                }

                videoServerTreeNodes.Add(serverTreeNode);
            }

            return videoServerTreeNodes;
        }

        private void AddNodes(string nodeName, IEnumerable<TreeNode> newNodes)
        {
            var parentNode = view.ServersAndCameras.Nodes[nodeName];
            view.AddNodes(parentNode, newNodes);
        }

        public void ChangeButtonStates(TreeNode treeNode)
        {
            var cameraSelected = treeNode?.Tag is Camera;
            var serverSelected = treeNode?.Tag is VideoServer;
            var dbServerSelected = treeNode?.Tag is DatabaseServer;
            var localAgentSelected = treeNode?.Tag == LocalAgent.Program;

            view.BtnNewCamera.Enabled = permissionManager.HasPermission(CameraManagementPermissions.Create) == AccessResult.Allowed &&
                permissionManager.HasPermission(ServerManagementPermissions.Update) == AccessResult.Allowed && serverSelected;

            view.BtnModify.Enabled = (permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed && cameraSelected) ||
                (permissionManager.HasPermission(ServerManagementPermissions.Update) == AccessResult.Allowed && serverSelected) ||
                (permissionManager.HasPermission(DatabaseServerManagementPermissions.Update) == AccessResult.Allowed && dbServerSelected) ||
                (permissionManager.HasPermission(SettingsManagementPermissions.UpdateStatic) == AccessResult.Allowed && localAgentSelected);
            
            view.BtnRemove.Enabled = (permissionManager.HasPermission(CameraManagementPermissions.Delete) == AccessResult.Allowed && cameraSelected) ||
                (permissionManager.HasPermission(ServerManagementPermissions.Delete) == AccessResult.Allowed && serverSelected) ||
                (permissionManager.HasPermission(DatabaseServerManagementPermissions.Delete) == AccessResult.Allowed && dbServerSelected);
            
            view.BtnProperties.Enabled = permissionManager.HasPermission(ServerManagementPermissions.Select) == AccessResult.Allowed && serverSelected ||
                (permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed && cameraSelected);
            
            view.BtnMotionDetection.Enabled = permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed && cameraSelected;
            
            view.BtnSynchronize.Enabled = permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed && serverSelected;
        }

        public void ShowServerAndCameraProperties()
        {
            if (view.ServersAndCameras.SelectedNode?.Tag is VideoServer server)
            {
                if (permissionManager.HasPermission(ServerManagementPermissions.Select) == AccessResult.Allowed)
                {
                    ShowForm<ServerAndCameraProperties>(server);
                }
                else
                {
                    var message = Lng.FormattedElem("User '{0}' has no permission to view server and camera properties.", args: permissionManager.CurrentUser);
                    logger.LogError(message);
                    throw new UnauthorizedAccessException(message);
                }
            }
            else if (view.ServersAndCameras.SelectedNode?.Tag is Camera camera)
            {
                if (permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed)
                {
                    if (ShowDialog<CameraProperties>(camera))
                    {
                        logger.LogInfo(CameraManagementPermissions.Update, "Camera '{0}' has been modified.", camera);
                    }
                    Load();
                }
                else
                {
                    var message = Lng.FormattedElem("User '{0}' has no permission to modify camera.", args: permissionManager.CurrentUser);
                    logger.LogError(message);
                    throw new UnauthorizedAccessException(message);
                }
            }
        }
    }
}
