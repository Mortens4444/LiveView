using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services;
using Database.Services.PasswordHashers;
using LiveView.Core.Dependencies;
using LiveView.Core.Dto;
using LiveView.Core.Enums.Keyboard;
using LiveView.Core.Enums.Network;
using LiveView.Core.Interfaces;
using LiveView.Core.Services;
using LiveView.Core.Services.MotionRecording;
using LiveView.Core.Services.Net;
using LiveView.Core.Services.Pipe;
using LiveView.Dto;
using LiveView.Enums;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Services;
using LiveView.Services.LicensePlates;
using LiveView.Services.MotionRecording;
using LiveView.Services.Moxa;
using LiveView.Services.Network;
using LiveView.Services.Serial;
using LiveView.Services.Template;
using LiveView.Services.VideoServer;
using LiveView.Services.Calls;
using LiveView.Services.Voice;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using Mtf.HardwareKey.Enums;
using Mtf.LanguageService;
using Mtf.LanguageService.Enums;
using Mtf.LanguageService.Windows.Forms;
using Mtf.MessageBoxes;
using Mtf.MessageBoxes.Enums;
using Mtf.Network.EventArg;
using Mtf.Network.Services;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using Mtf.Police.Services;
using Mtf.Serial.Enums;
using Mtf.Serial.SerialDevices;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NetworkServer = Mtf.Network.Server;

namespace LiveView.Presenters
{
    public class MainPresenter : BasePresenter
    {
        private const string UserShouldHaveAtLeastPriority = "User '{0}' should have at least '{1}' secondary logon priority.";
        private static readonly List<NetworkCommand> PtzCommands = new List<NetworkCommand> { NetworkCommand.PanToEast, NetworkCommand.PanToEastAndTiltToNorth, NetworkCommand.PanToEastAndTiltToSouth, NetworkCommand.PanToWest, NetworkCommand.PanToWestAndTiltToNorth, NetworkCommand.PanToWestAndTiltToSouth, NetworkCommand.TiltToNorth, NetworkCommand.TiltToSouth, NetworkCommand.StopPanAndTilt, NetworkCommand.StopZoom, NetworkCommand.ZoomIn, NetworkCommand.ZoomOut, NetworkCommand.MoveToPresetZero };

        private const int UnknownDatabaseUsage = -1;

        /// <summary>The error closes itself: LiveView may start when nobody is there.</summary>
        private const int ServerErrorShownInMs = 30000;

        private static readonly TimeSpan DatabaseUsageRefreshInterval = TimeSpan.FromMinutes(1);

        /// <summary>The same limit as the one of the cameras.</summary>
        private readonly RestartLimiter sequenceRestartLimiter = new RestartLimiter(CameraProcessStarter.MaxRestarts, CameraProcessStarter.RestartInterval);

        private SltWatchdog watchdog;

        public ILogger<MainForm> Logger { get; }

        private readonly CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
        private readonly Uptime uptime;
        private readonly ICameraRepository cameraRepository;
        private readonly ICameraFunctionRepository cameraFunctionRepository;
        private readonly IServiceProvider serviceProvider;
        private readonly IMapRepository mapRepository;
        private readonly IActionObjectRepository actionObjectRepository;
        private readonly IUserRepository userRepository;
        private readonly IUserEventRepository userEventRepository;
        private readonly ITemplateRepository templateRepository;
        public const int HomeHotkeyId = 1;

        private readonly IPersonalOptionsRepository personalOptionsRepository;
        private readonly PermissionManager<User> permissionManager;
        private readonly MainPresenterDependencies mainPresenterDependencies;
        private readonly MonitorSelector selector = new MonitorSelector(new TtlOutput());
        private readonly TemplateStarter templateStarter;
        private readonly PermissionSetter permissionSetter;

        private IMainView view;
        private MapLoader mapLoader;
        private KBD300A kBD300A;
        private JoystickConnection joystickConnection;
        private string kbd300ACOMPort = String.Empty;
        private RecorderMotionMonitor recorderMotionMonitor;

        /// <summary>Static like the full screen cameras: the Control Center sends its PTZ commands through <see cref="SendToFullScreenCamera"/> too.</summary>
        private static MotionPopupPtz motionPopupPtz;

        /// <summary>The joystick has no buttons that could be disabled.</summary>
        private static PtzMessageFilter fullScreenPtz;

        /// <summary>Stops the 32-bit program that watches the motion triggered cameras; null when it does not run.</summary>
        private CancellationTokenSource motionWatching;
        private LicensePlateMonitor licensePlateMonitor;
        private LicensePlatesForm licensePlatesForm;
        private WantedPersonsForm wantedPersonsForm;
        private Picture3DForm picture3DForm;
        private FaceMatchForm faceMatchForm;
        private PhoneCallForm phoneCallForm;
        private volatile int databaseUsage = UnknownDatabaseUsage;
        private readonly RepeatedErrorFilter repeatedErrorFilter = new RepeatedErrorFilter(TimeSpan.FromMinutes(10));
        private readonly ConditionalWeakTable<Socket, MessageLineBuffer> messageLineBuffers = new ConditionalWeakTable<Socket, MessageLineBuffer>();

        public MainPresenter(MainPresenterDependencies dependencies, PermissionSetterDependencies permissionSetterDependencies)
            : base(dependencies)
        {
            //selector.SelectMonitors(Enums.LiveView.LiveView1);
            permissionSetter = new PermissionSetter(permissionSetterDependencies);
            mainPresenterDependencies = dependencies;
            Logger = dependencies.Logger;
            cameraRepository = dependencies.CameraRepository;
            cameraFunctionRepository = dependencies.CameraFunctionRepository;
            serviceProvider = dependencies.ServiceProvider;
            mapRepository = dependencies.MapRepository;
            actionObjectRepository = dependencies.ActionObjectRepository;
            userRepository = dependencies.UserRepository;
            templateRepository = dependencies.TemplateRepository;
            personalOptionsRepository = dependencies.PersonalOptionsRepository;
            permissionManager = dependencies.PermissionManager;
            userEventRepository = dependencies.UserEventRepository;
            uptime = new Uptime();
            templateStarter = new TemplateStarter(permissionManager, dependencies.AgentRepository, dependencies.TemplateProcessRepository, Logger);
            _ = GetControlCenter();

            var cancellationToken = cancellationTokenSource.Token;
            Task.Run(() => MonitorApplications(cancellationToken));
            Globals.CameraAccessChanged += (sender, e) => RefreshCameraAccess();
        }

        /// <summary>The permissions are read at login: without this a new camera would have no picture on the map until the next login.</summary>
        private void RefreshCameraAccess()
        {
            if (permissionManager.CurrentUser?.Tag == null)
            {
                return;
            }

            permissionSetter.SetGroups(permissionManager.CurrentUser);
            permissionManager.ApplyPermissionsOnControls(view.GetSelf());
            mapLoader?.RefreshCameraPictures();
            licensePlateMonitor?.RefreshCameras();
            RestartMotionWatching();
        }

        /// <summary>Watches the sequences, the cameras and the agents. An error of one of them must not stop the others or the monitoring.</summary>
        private void MonitorApplications(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TryCheck("Checking the sequences", CheckSequenceApplications);
                TryCheck("Checking the cameras", CheckCameraApplications);
                TryCheck("Checking the agents", CheckAgents);
                Thread.Sleep(1000);
            }
        }

        private void TryCheck(string description, Action check)
        {
            try
            {
                check();
            }
            catch (Exception ex)
            {
                LogRepeatedException(description, ex);
            }
        }

        private void LogRepeatedException(string description, Exception exception)
        {
            if (repeatedErrorFilter.ShouldLog(description, exception, DateTime.UtcNow))
            {
                Logger.LogException(exception, description);
            }
        }

        private void CheckAgents()
        {
            var now = DateTimeOffset.Now;
            var toRemove = new HashSet<string>();

            foreach (var agent in Globals.AgentPingTimes)
            {
                if (now - agent.Value > TimeSpan.FromSeconds(3) || !Globals.Agents.TryGetValue(agent.Key, out var agentSocket) || !agentSocket.Connected)
                {
                    toRemove.Add(agent.Key);
                }
            }

            foreach (var key in toRemove)
            {
                TryCheck($"Removing the agent {key}", () =>
                {
                    Globals.Agents.TryGetValue(key, out var agentSocket);
                    Globals.RemoveAgent(key);

                    // An agent registers itself only when it connects. One that has only been silent for a while (busy network or computer) would not
                    // come back on a connection left open: closing it makes the agent connect and register again.
                    agentSocket?.Close();
                });
            }
        }

        /// <summary>
        /// Removes the cameras that stopped without unregistering themselves. The ones started by this LiveView are handled
        /// (and restarted after a crash) by <see cref="CameraProcessStarter"/>.
        /// </summary>
        private void CheckCameraApplications()
        {
            foreach (var cameraProcess in Globals.CameraProcessInfo)
            {
                TryCheck("Checking a camera", () =>
                {
                    var cameraProcessInfo = cameraProcess.Value;
                    if (LocalIpAddressChecker.IsLocal(cameraProcessInfo.LocalEndPoint)
                        ? !CameraProcessStarter.IsWatched(cameraProcessInfo.ProcessId) && !IsProcessRunning(cameraProcessInfo.ProcessId)
                        : !cameraProcess.Key.Connected)
                    {
                        Globals.CameraProcessInfo.TryRemove(cameraProcess.Key, out _);
                    }
                });
            }
        }

        private static bool IsProcessRunning(int processId)
        {
            try
            {
                using (Process.GetProcessById(processId))
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private void CheckSequenceApplications()
        {
            var sequence = Path.GetFileNameWithoutExtension(Database.Constants.SequenceExe);
            var sequenceProcesses = Process.GetProcessesByName(sequence);
            foreach (var sequenceProcess in Globals.SequenceProcesses)
            {
                TryCheck("Checking a sequence", () => CheckSequenceApplication(sequenceProcess, sequenceProcesses));
            }
        }

        private void CheckSequenceApplication(KeyValuePair<string, SequenceProcessInfo> sequenceProcess, Process[] sequenceProcesses)
        {
            if (sequenceProcess.Value.IsLocalSequence)
            {
                if (!sequenceProcesses.Any(sp => sp.Id == sequenceProcess.Value.ProcessId) && sequenceProcess.Value.SequenceId.HasValue)
                {
                    Globals.SequenceProcesses.TryRemove(sequenceProcess.Key, out _);
                    ControlCenterPresenter.RemoveSequence(sequenceProcess.Value.ProcessId);
                    RestartSequence(sequenceProcess.Value);
                }
            }
            else if (sequenceProcess.Value.SequenceSocket?.Connected != true)
            {
                // Its process has stopped without unregistering itself (e.g. it was killed), or the computer of the agent is not available.
                Globals.SequenceProcesses.TryRemove(sequenceProcess.Key, out _);
            }
        }

        /// <summary>Only for a sequence that stopped without unregistering itself (it crashed or it was killed). One that always crashes is not started again forever.</summary>
        private void RestartSequence(SequenceProcessInfo sequence)
        {
            var sequenceId = sequence.SequenceId.Value;
            var displayId = sequence.GetDisplayId();
            if (sequenceRestartLimiter.TryRestart($"{sequenceId} {displayId}", DateTime.UtcNow))
            {
                Logger.LogWarning("Sequence {SequenceId} stopped unexpectedly on display {DisplayId}, it is started again.", sequenceId, displayId);
                ControlCenterPresenter.AddSequence(ControlCenterPresenter.StartSequence(sequenceId, displayId, sequence.IsMdi, permissionManager.CurrentUser?.Tag.Id ?? 0, Logger));
                return;
            }

            Logger.LogError("Sequence {SequenceId} is not started again on display {DisplayId}, it stopped too many times.", sequenceId, displayId);
            var name = serviceProvider.GetRequiredService<ISequenceRepository>().Select(sequenceId)?.Name ?? sequenceId.ToString();
            var message = Lng.FormattedElem("Sequence '{0}' is not started again, because it stopped too many times. See the log for details.", args: name);

            // Not here: the monitoring must go on while the message is shown. It closes itself: LiveView may run where nobody is there.
            _ = Task.Run(() => view.InvokeAction(() => ErrorBox.Show(Lng.Elem("General error"), message, ServerErrorShownInMs)));
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IMainView;
        }

        public override void Load()
        {
            Logger.LogInfo(ApplicationManagementPermissions.Start, "Application started.");
            //MousePointer.ShowOnCtrlKey();
            BindHomeKey();
            Globals.GeneralOptionsChanged += (sender, e) => BindHomeKey();
            Globals.GeneralOptionsChanged += (sender, e) => LoadKbd300A();
            StartServer();
            WebServerStarter.StartWhenTurnedOn(generalOptionsRepository, Logger);
            LocalAgentStarter.StartWhenTurnedOn(generalOptionsRepository, Logger);
            LoadFirstMap();
            LoadEvents();
            Globals.UserEventsChanged += (sender, e) => LoadEvents();
            CheckLanguageFile();
            fullScreenPtz = new PtzMessageFilter(MayUsePtz);
            StartJoystick();
            StartRecorderMotionMonitor();
            StartLicensePlateMonitor();
            StartMotionTriggeredCameras();
            _ = MonitorDatabaseUsageAsync(cancellationTokenSource.Token);
        }

        /// <summary>Keeps the database usage of the status bar up to date (<see cref="SetUptime"/> shows it). There is no usage in in-memory mode.</summary>
        private async Task MonitorDatabaseUsageAsync(CancellationToken cancellationToken)
        {
            if (Database.Services.DatabaseInitializer.IsInMemoryStorage)
            {
                return;
            }

            var failed = false;
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    databaseUsage = await Task.Run(() => new Mtf.Database.BaseRepository(Database.Services.DatabaseInitializer.ConnectionString).GetDatabaseUsagePercentageWithLimit(), cancellationToken).ConfigureAwait(false);
                    failed = false;
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    databaseUsage = UnknownDatabaseUsage;
                    if (!failed)
                    {
                        // Only once, not in every minute while the database is not accessible.
                        failed = true;
                        Logger.LogException(ex);
                    }
                }

                try
                {
                    await Task.Delay(DatabaseUsageRefreshInterval, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private void LoadEvents()
        {
            var userEvents = userEventRepository.SelectAll();
            view.LvUserEvents.AddItems(userEvents, (userEvent) =>
            {
                var result = new ListViewItem(userEvent.Name) { Tag = userEvent, ToolTipText = userEvent.Note };
                result.SubItems.Add(userEvent.Note);
                return result;
            });

            // The permissions of a deleted event are not valid any more.
            var actualUserEvent = PermissionSetter.ActualUserEvent;
            if (actualUserEvent != null && permissionManager.CurrentUser != null && userEvents.All(userEvent => userEvent.Id != actualUserEvent.Id))
            {
                ChangeEvent(null);
            }

            ShowUsedParts();
        }

        private void ShowUsedParts()
        {
            view.ShowUsedParts(permissionManager.CurrentUser?.Username);
        }

        private void StartServer()
        {
            var serverPort = AppConfig.GetUInt16WithThrowOnError(Database.Constants.LiveViewServerListenerPort);
            if (serverPort != default)
            {
                Globals.VoiceReceiver = new VoiceReceiver(CameraStreamPassword.Get, sampleRate => new WaveOutPlayer(sampleRate), Logger);
                Globals.PhoneCalls = new PhoneCalls(CameraStreamPassword.Get, Globals.SendMessage, (captured, microphoneFailed) => new ComputerCallSound(captured, microphoneFailed, () => Globals.PhoneCalls.MicrophoneId), GetCallRefusal, Logger);
                Globals.PhoneCalls.Changed += PhoneCalls_Changed;
                Globals.Server = new NetworkServer(listenerPort: serverPort);
                Globals.Server.DataArrived += DataArrivedEventHandler;
                var error = ServerStarter.TryStart(Globals.Server.Start, 10, TimeSpan.FromMilliseconds(500));
                if (error == null)
                {
                    // The applications started on this machine (CameraApp, Sequence) inherit this environment variable, which overrides
                    // LiveView.Server.IpAddress of their config (see AppConfig): they reach this server on the loopback address,
                    // independently of the network the machine is connected to. Agents on other machines still use their config.
                    Environment.SetEnvironmentVariable(Database.Constants.LiveViewServerIpAddress, IPAddress.Loopback.ToString());
                    view.TsslServerData.Text = $"{Globals.Server.Socket.LocalEndPoint} ({Lng.Elem("Listening on")}: {String.Join(", ", NetUtils.GetLocalIPAddresses(AddressFamily.InterNetwork))})";
                    Globals.IsServerStarted = true;
                }
                else
                {
                    // LiveView works without its server, but it cannot control the cameras and the sequences, and the agents cannot connect.
                    var message = $"{Lng.Elem("The server of LiveView cannot be started, the port is in use:")} {serverPort}";
                    Logger.LogException(error, message);
                    view.TsslServerData.Text = message;
                    ErrorBox.Show(Lng.Elem("General error"), message, ServerErrorShownInMs);
                }
            }
        }

        /// <summary>Only when it is turned on in the general options: while it is bound, no other program gets the Home key.</summary>
        private void BindHomeKey()
        {
            var handle = view.GetHandle();
            Core.Services.WinAPI.UnregisterHotKey(handle, HomeHotkeyId);
            var isBound = false;
            if (generalOptionsRepository.Get(Setting.HomeKeySetsMousePosition, false))
            {
                isBound = Core.Services.WinAPI.RegisterHotKey(handle, HomeHotkeyId, ModifierKeys.NO_MODIFIER, VirtualKeyCodes.VK_HOME);
                if (!isBound)
                {
                    Logger.LogWarning("The Home key cannot be bound, another program uses it.");
                }
            }

            view.TsmiPositioningMousePointer.ShortcutKeyDisplayString = isBound ? "Home" : null;
        }

        /// <summary>The Control Center opens the cameras. When it is closed, a new one does it, which is not shown.</summary>
        private ControlCenter GetControlCenter()
        {
            if (Globals.ControlCenter == null || Globals.ControlCenter.IsDisposed)
            {
                Globals.ControlCenter = CreateForm<ControlCenter>();
                Globals.ControlCenter.SetPresenter();
                Globals.ControlCenter.Initialize();
            }

            return Globals.ControlCenter;
        }

        private void ShowControlCenter()
        {
            if (generalOptionsRepository.Get(Setting.OpenControlCenterWhenProgramStarts, true) && generalOptionsRepository.Get(Setting.ControlCenterIsOpen, true))
            {
                if (Globals.ControlCenter != null)
                {
                    Globals.ControlCenter.Close();
                }
                Globals.ControlCenter = ShowForm<ControlCenter>();
            }
        }

        public void AutoLoadTemplate()
        {
            var templates = templateRepository.SelectAll();
            var templateToLoad = generalOptionsRepository.Get(Setting.AutoLoadedTemplate, String.Empty);
            var autoLoadTemplate = templates.FirstOrDefault(template => template.TemplateName == templateToLoad);
            if (autoLoadTemplate != null)
            {
                templateStarter.StartTemplate(autoLoadTemplate);
            }
        }

        /// <summary>The joystick moves the full screen camera, or without one the camera of the topmost motion popup.</summary>
        private void StartJoystick()
        {
            joystickConnection = new JoystickConnection(SendMessageToFullScreenCamera, isConnected => view.InvokeAction(() => ShowJoystick(isConnected)), Logger);
            ShowJoystick(joystickConnection.Connect());
        }

        private void ShowJoystick(bool isConnected)
        {
            view.TsslJoystick.Text = isConnected ? Lng.Elem("Joystick initialized.") : Lng.Elem("Joystick not found.");
        }

        /// <summary>
        /// A popup shows the cameras of the recorder service while there is motion on them. While no camera is shown in full screen,
        /// the joystick and the PTZ buttons of the Control Center move the camera of the topmost popup, with the permissions of these buttons.
        /// </summary>
        private void StartRecorderMotionMonitor()
        {
            motionPopupPtz = new MotionPopupPtz(GetCameraFunctions, CreateCameraCommandSender, MayUsePtz);
            recorderMotionMonitor = new RecorderMotionMonitor(cameraRepository, permissionManager, GetFullscreenCameraBounds, cameraId => IsOpenInFullScreen(Globals.CameraProcessInfo.Values, cameraId), motionPopupPtz, Logger);
            recorderMotionMonitor.Start();
        }

        private bool MayUsePtz(CameraFunctionType function)
        {
            return PtzPermission.MayUse(function, HasPermission);
        }

        private bool HasPermission(CameraManagementPermissions permission)
        {
            return permissionManager.HasPermission(permission) == AccessResult.Allowed;
        }

        /// <summary>The custom commands of a camera. It is called on the thread of the joystick too, which must not end because the database cannot be read.</summary>
        private IEnumerable<CameraFunction> GetCameraFunctions(Camera camera)
        {
            try
            {
                return cameraFunctionRepository.SelectWhere(new { CameraId = camera.Id });
            }
            catch (Exception ex)
            {
                LogRepeatedException("The custom commands of the camera of a motion popup cannot be read.", ex);
                return Enumerable.Empty<CameraFunction>();
            }
        }

        /// <summary>
        /// Sends the commands of a camera one after the other in the background, like its full screen window would.
        /// A refused command is shown once for every reason: a joystick sends many commands, and all of them fail for the same reason.
        /// </summary>
        private Action<string> CreateCameraCommandSender(Camera camera)
        {
            var queue = new CameraCommandQueue(url => UriCaller.SendCommand(url));
            string shownError = null;
            queue.Failed += error =>
            {
                if (Interlocked.Exchange(ref shownError, error) != error)
                {
                    Logger.LogWarning("Camera '{CameraName}' did not accept a PTZ command: {Reason}", camera.CameraName, error);
                    _ = Task.Run(() => ErrorBox.Show(Lng.Elem("General error"), $"{camera.CameraName}: {Lng.Elem(error)}"));
                }
            };
            return queue.Send;
        }

        private static string WantedPlatesFileName => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sziltech", "LiveView", "WantedLicensePlates.txt");

        /// <summary>Reads the license plates of the cameras that are selected for it, and shows a wanted one at once.</summary>
        private void StartLicensePlateMonitor()
        {
            var pictures = serviceProvider.GetRequiredService<MapObjectPictures>();
            licensePlateMonitor = new LicensePlateMonitor(cameraRepository, serviceProvider.GetRequiredService<IReadLicensePlateRepository>(),
                serviceProvider.GetRequiredService<IRoadSectionRepository>(), serviceProvider.GetRequiredService<ISpeedViolationRepository>(),
                new SeenLicensePlateLog(serviceProvider.GetRequiredService<ISeenLicensePlateRepository>(), generalOptionsRepository, Logger),
                new WantedPlateCache(new KoralService(), WantedPlatesFileName, Logger, () => PoliceLists.GetWantedPlates(Logger)),
                camera => CameraPermissionChecker.MayView(permissionManager.CurrentUser, camera),
                camera => pictures.Open(MapActionType.OpenCamera, camera.Id), Logger);
            licensePlateMonitor.Seen += (sender, sighting) =>
            {
                if (sighting.Status != LicensePlateStatus.NotWanted)
                {
                    ShowLicensePlates();
                    licensePlatesForm.Select(sighting);
                    System.Media.SystemSounds.Exclamation.Play();
                }
            };
            licensePlateMonitor.Start();
        }

        public void ShowLicensePlates()
        {
            if (licensePlatesForm == null || licensePlatesForm.IsDisposed)
            {
                licensePlatesForm = new LicensePlatesForm(licensePlateMonitor, serviceProvider.GetRequiredService<IReadLicensePlateRepository>(), serviceProvider.GetRequiredService<IRoadSectionRepository>(),
                    serviceProvider.GetRequiredService<ISpeedViolationRepository>(), cameraRepository, permissionManager, Logger);
                licensePlatesForm.Show();
            }

            if (licensePlatesForm.WindowState == FormWindowState.Minimized)
            {
                licensePlatesForm.WindowState = FormWindowState.Normal;
            }

            licensePlatesForm.Activate();
        }

        public void ShowWantedPersons()
        {
            if (wantedPersonsForm == null || wantedPersonsForm.IsDisposed)
            {
                wantedPersonsForm = new WantedPersonsForm(serviceProvider.GetRequiredService<MapObjectPictures>(), cameraRepository, permissionManager);
                wantedPersonsForm.Show();
            }

            if (wantedPersonsForm.WindowState == FormWindowState.Minimized)
            {
                wantedPersonsForm.WindowState = FormWindowState.Normal;
            }

            wantedPersonsForm.Activate();
        }

        public void ShowPicture3D()
        {
            if (picture3DForm == null || picture3DForm.IsDisposed)
            {
                picture3DForm = new Picture3DForm(serviceProvider.GetRequiredService<MapObjectPictures>(), cameraRepository, permissionManager, generalOptionsRepository, new DepthProcess(Logger));
                picture3DForm.Show();
            }

            if (picture3DForm.WindowState == FormWindowState.Minimized)
            {
                picture3DForm.WindowState = FormWindowState.Normal;
            }

            picture3DForm.Activate();
        }

        public void ShowFaceMatch()
        {
            if (faceMatchForm == null || faceMatchForm.IsDisposed)
            {
                faceMatchForm = new FaceMatchForm(serviceProvider.GetRequiredService<MapObjectPictures>(), cameraRepository, permissionManager, new FaceMatchProcess(Logger),
                    generalOptionsRepository: generalOptionsRepository);
                faceMatchForm.Show();
            }

            if (faceMatchForm.WindowState == FormWindowState.Minimized)
            {
                faceMatchForm.WindowState = FormWindowState.Normal;
            }

            faceMatchForm.Activate();
        }

        public void ShowPhoneCall()
        {
            if (phoneCallForm == null || phoneCallForm.IsDisposed)
            {
                var ownCameras = OwnCamera.CreateList(cameraRepository.SelectAll().Where(camera => CameraPermissionChecker.MayView(permissionManager.CurrentUser, camera)), mainPresenterDependencies.VideoSourceRepository);
                phoneCallForm = new PhoneCallForm(Globals.PhoneCalls, CallablePhone.GetConnected, ownCameras, serviceProvider.GetRequiredService<MapObjectPictures>(), CameraStreamPassword.Get, generalOptionsRepository, Logger);
                phoneCallForm.Show();
            }

            if (phoneCallForm.WindowState == FormWindowState.Minimized)
            {
                phoneCallForm.WindowState = FormWindowState.Normal;
            }

            phoneCallForm.Activate();
        }

        /// <summary>A phone that calls LiveView opens the window of the calls. It is raised on any thread.</summary>
        private void PhoneCalls_Changed(object sender, PhoneCall call)
        {
            if (call.State == PhoneCallState.Ringing)
            {
                view.GetSelf().BeginInvoke(ShowPhoneCall);
            }
        }

        private string GetCallRefusal()
        {
            return permissionManager.CurrentUser == null ? "Nobody is logged in to LiveView, so nobody can answer." : null;
        }

        /// <summary>
        /// Where the Control Center opens a full screen camera on this computer: on its selected display or on the full screen display, see the display settings.
        /// The primary screen when neither is available (e.g. a display of an agent is selected, and no full screen display is chosen).
        /// </summary>
        private Rectangle GetFullscreenCameraBounds()
        {
            if (generalOptionsRepository.Get<bool>(Setting.ShowOnSelectedDisplayWhenOpenedFromControlCenter))
            {
                var selectedDisplay = Globals.ControlCenter?.CachedDisplays?.FirstOrDefault(display => display.Selected && !display.IsRemote);
                if (selectedDisplay != null)
                {
                    return selectedDisplay.Bounds;
                }
            }

            var fullscreenDisplay = serviceProvider.GetRequiredService<IDisplayRepository>().GetFullscreenDisplay();
            var localDisplay = fullscreenDisplay == null
                ? null
                : serviceProvider.GetRequiredService<IDisplayManager>().GetAll().FirstOrDefault(display => !display.IsRemote && display.GetId() == fullscreenDisplay.Id);
            return localDisplay?.Bounds ?? Screen.PrimaryScreen.Bounds;
        }

        private void StartMotionTriggeredCameras()
        {
            if (Environment.Is64BitProcess)
            {
                RestartMotionWatching();
                return;
            }

            MotionWatching.Start(serviceProvider, Logger, (camera, partner) => partner == null ? CreateForm<MotionPopup>(camera) : CreateForm<MotionPopup>(camera, partner),
                (ex, description) => LogRepeatedException(description, ex));
        }

        /// <summary>
        /// The video control is 32-bit: a 64-bit LiveView has the motion triggered cameras watched by its 32-bit program. That one knows only the user it was started for,
        /// so it is started again when the user or the permissions change, and it does not run while nobody is logged in.
        /// </summary>
        private void RestartMotionWatching()
        {
            if (!Environment.Is64BitProcess)
            {
                return; // Watched here, with the user who is logged in at the motion.
            }

            motionWatching?.Cancel();
            motionWatching?.Dispose();
            motionWatching = null;

            var user = permissionManager.CurrentUser?.Tag;
            if (user != null && cameraRepository.SelectMotionTriggeredCameras().Any(c => c.MotionTrigger != null))
            {
                motionWatching = new CancellationTokenSource();
                _ = VideoWindowProcess.RunAsync(VideoWindows.Motion, user.Id, motionWatching.Token);
            }
        }

        public void LoadLanguage(long userId)
        {
            var implementedLanguage = (ImplementedLanguage)personalOptionsRepository.Get(Setting.Language, userId, Constants.HungarianLanguageIndex);
            Lng.DefaultLanguage = Enum.TryParse(implementedLanguage.ToString(), out Mtf.LanguageService.Enums.Language selectedLanguage) ? selectedLanguage : Mtf.LanguageService.Enums.Language.Hungarian;
            LiveViewTranslator.Translate();
            Translator.Translate(view.GetSelf());
            generalOptionsRepository.Set(Setting.DarkMode, personalOptionsRepository.Get(Setting.DarkMode, userId, true));
            ShowControlCenter();
        }

        public void StartWatchdog()
        {
            var watchdogPort = generalOptionsRepository.Get(Setting.WatchdogPort, String.Empty);
            if (!String.IsNullOrEmpty(watchdogPort))
            {
                try
                {
                    if (watchdogPort == GeneralOptionsPresenter.AutoDetect)
                    {
                        try
                        {
                            watchdogPort = SltWatchdog.GetPortName(WatcdogType.USB);
                        }
                        catch (InvalidOperationException)
                        {
                            watchdogPort = SltWatchdog.GetPortName(WatcdogType.COM);
                        }
                    }
                    watchdog = new SltWatchdog(watchdogPort);
                    watchdog.StartPetting();
                }
                catch (Exception ex)
                {
                    ShowError($"{Lng.Elem(ex.Message)} ({watchdogPort})");
                }
            }
        }

        public static void SendMessageToSequenceOnDisplay(DisplayDto display, string message)
        {
            foreach (var sequenceProcess in Globals.SequenceProcesses)
            {
                if (sequenceProcess.Value.IsShownOn(display))
                {
                    _ = Globals.SendMessage(sequenceProcess.Value.SequenceSocket, message);
                }
            }
        }

        /// <summary>
        /// Sends a command to the camera that is shown in full screen; without one a PTZ command moves the camera of the topmost motion popup.
        /// Returns false when there is neither of them. A command the user has no permission for is not sent.
        /// </summary>
        public static bool SendToFullScreenCamera(string message)
        {
            if (Globals.HardwareKey.LiveViewEdition == LiveViewEdition.Basic &&
                PtzCommands.Any(cmd => message.StartsWith(cmd.ToString())))
            {
                return true;
            }

            var info = GetFullScreenInfo();
            if (info.Key == null)
            {
                return motionPopupPtz?.Send(message) ?? false;
            }

            // A camera that was moved in its popup would not get its stop any more.
            motionPopupPtz?.Release();
            if (fullScreenPtz?.MaySend(message) == true)
            {
                _ = Globals.SendMessage(info.Key, message);
            }

            return true;
        }

        public static void SendMessageToFullScreenCamera(string message)
        {
            _ = SendToFullScreenCamera(message);
        }

        private static KeyValuePair<Socket, CameraProcessInfo> GetFullScreenInfo()
        {
            var cameraProcessId = GetProcessId(ControlCenterPresenter.CameraProcess);
            return GetFullScreenInfo(Globals.CameraProcessInfo, cameraProcessId);
        }

        /// <summary>The camera opened from the Control Center comes first: the others were started by a template or by an agent.</summary>
        public static KeyValuePair<Socket, CameraProcessInfo> GetFullScreenInfo(IEnumerable<KeyValuePair<Socket, CameraProcessInfo>> cameras, int? cameraProcessId)
        {
            return cameras
                .Where(camera => camera.Value.DisplayId != null)
                .OrderByDescending(camera => camera.Value.ProcessId == cameraProcessId)
                .FirstOrDefault();
        }

        /// <summary>On this computer: a camera that an agent shows on another one cannot be seen here.</summary>
        public static bool IsOpenInFullScreen(IEnumerable<CameraProcessInfo> cameras, int cameraId)
        {
            return cameras.Any(camera => camera.CameraId == cameraId && camera.DisplayId != null && LocalIpAddressChecker.IsLocal(camera.LocalEndPoint));
        }

        private static int? GetProcessId(Process process)
        {
            try
            {
                return process?.Id;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        private void CheckLanguageFile()
        {
            var actualHash = generalOptionsRepository.Get(Setting.LanguageFileHash, LanguageFileChangedPresenter.OriginalLanguageFileHash);
            if (LanguageFileChangedPresenter.IsModified(actualHash))
            {
                ShowForm<LanguageFileChangedForm>();
            }
        }

        private void DataArrivedEventHandler(object sender, DataArrivedEventArgs e)
        {
            ICommand lastCommand = null;
            try
            {
                var lines = messageLineBuffers.GetValue(e.Socket, _ => new MessageLineBuffer()).Append(e.Data);
                var commands = CommandFactory.Create(lines, e.Socket, mainPresenterDependencies);
                foreach (var command in commands)
                {
                    lastCommand = command;
                    command.Execute();
                    Console.WriteLine($"{command.GetType().Name} executed.");
                }
            }
            catch (Exception ex)
            {
                var description = $"Cannot execute command: {lastCommand?.GetType().Name ?? "N/A"}";
                LogRepeatedException(description, ex);
                DebugErrorBox.Show(new InvalidOperationException(description, ex));
            }
        }

        public Mtf.Permissions.Models.User<User> PrimaryLogon()
        {
            var user = userRepository.Login(UserPasswordHasher.UsernameEncrypt(view.TbUsername.Text),
                UserPasswordHasher.Hash(view.TbPassword.Password));
            if (user == null)
            {
                ShowError("Invalid username or password");
                return null;
            }

            var result = new Mtf.Permissions.Models.User<User>
            {
                Username = user.Username,
                Tag = user
            };
            permissionSetter.SetGroups(result);

            if (user.NeededSecondaryLogonPriority > 0)
            {
                var secondaryLogonForm = ShowFormAsDialog<LoginForm>();
                if (secondaryLogonForm.DialogResult != DialogResult.OK)
                {
                    return null;
                }

                if (secondaryLogonForm.SecondaryUser.SecondaryLogonPriority < user.NeededSecondaryLogonPriority)
                {
                    var message = Lng.FormattedElem(UserShouldHaveAtLeastPriority, args: new object[] { secondaryLogonForm.SecondaryUser, user.NeededSecondaryLogonPriority });
                    ShowError(message);
                    return null;
                }
            }

            return result;
        }

        public bool Exit()
        {
            if (view.ShowConfirm(Lng.Elem("Confirmation"), Lng.Elem("Are you sure you want to exit?"), Decide.No))
            {
                cancellationTokenSource?.CancelAndDispose(); // First of all: the monitoring would start the closed sequences again.
                ControlCenterPresenter.CloseSequenceApplications();
                recorderMotionMonitor?.Dispose();
                joystickConnection?.Dispose();
                StopStartedApplications();
                Globals.PhoneCalls?.Dispose();
                var handle = view.GetHandle();
                Core.Services.WinAPI.UnregisterHotKey(handle, HomeHotkeyId);
                Globals.Server?.Stop();
                watchdog?.StopPetting();
                kBD300A?.Dispose();
                Logger.LogInfo(ApplicationManagementPermissions.Exit, "Application stopped.");
                Environment.Exit(0);
                return true;
            }
            return false;
        }

        public void SetCursorPosition()
        {
            view.SetCursorPosition();
            SendKeys.Send("^");
        }

        public void SetUptime()
        {
            var osUptime = uptime.GetOs();
            var appUptime = uptime.GetApp();
            view.SetUptime(osUptime, appUptime);
            view.SetDatabaseUsage(databaseUsage);
        }

        public void LoadFirstMap()
        {
            var maps = mapRepository.SelectAll();
            if (maps.Count > 0)
            {
                var map = MapDto.FromModel(maps.First(), actionObjectRepository);
                if (mapLoader == null)
                {
                    mapLoader = ActivatorUtilities.CreateInstance<MapLoader>(serviceProvider, view.PbMap, view.TtHint);
                    mapLoader.CameraObjectClicked += MapLoader_CameraObjectClicked;
                    mapLoader.VideoSourceObjectClicked += MapLoader_VideoSourceObjectClicked;
                    mapLoader.PresetObjectClicked += MapLoader_PresetObjectClicked;
                    mapLoader.Changed += (sender, e) => ShowCameraPicturesButton();
                    var showEveryPicture = generalOptionsRepository.Get(Setting.ShowEveryCameraPictureOnMap, -1);
                    mapLoader.ShowEveryPicture = showEveryPicture < 0 ? null : showEveryPicture > 0;
                }
                mapLoader.LoadMap(map);
            }
            else
            {
                mapLoader?.Clear();
                view.PbMap.Image = Properties.Resources.IPVS47;
                view.PbMap.Controls.Clear();
            }
        }

        public void ToggleCameraPictures()
        {
            if (mapLoader == null)
            {
                return;
            }

            mapLoader.ToggleCameraPictures();
            generalOptionsRepository.Set(Setting.ShowEveryCameraPictureOnMap, mapLoader.ShowEveryPicture == true ? 1 : 0);
        }

        private void ShowCameraPicturesButton()
        {
            view.BtnCameraPictures.Visible = mapLoader.HasCameras;
            view.BtnCameraPictures.Text = Lng.Elem(mapLoader.ShowsEveryPicture ? "Hide all camera pictures" : "Show all camera pictures");
            // The 3D view is made later, over the picture of the map.
            view.BtnCameraPictures.BringToFront();
        }

        private void MapLoader_VideoSourceObjectClicked(CustomEventArgs.VideoSourceObjectClickedEventArgs e)
        {
            GetControlCenter().StartVideoSource(e.VideoSource);
        }

        private void MapLoader_CameraObjectClicked(CustomEventArgs.CameraObjectClickedEventArgs e)
        {
            GetControlCenter().StartCamera(e.Camera);
        }

        /// <summary>Moves the camera of the map object to its preset. The camera is not opened.</summary>
        private void MapLoader_PresetObjectClicked(CustomEventArgs.PresetObjectClickedEventArgs e)
        {
            if (e.Camera == null || e.FunctionType == null)
            {
                ShowError("The camera or the preset of this map object does not exist any more.");
                return;
            }

            if (permissionManager.HasPermission(CameraManagementPermissions.Preset) != AccessResult.Allowed
                || permissionManager.HasCameraPermission(e.Camera.PermissionCamera) != AccessResult.Allowed)
            {
                ShowError(Lng.FormattedElem("User '{0}' has no permission to use the presets of camera '{1}'.", args: new object[] { permissionManager.CurrentUser, e.Camera }));
                return;
            }

            var cameraFunction = cameraFunctionRepository.SelectWhere(new { CameraId = e.Camera.Id }).FirstOrDefault(item => item.FunctionId == e.FunctionType);
            if (cameraFunction == null)
            {
                ShowError(GetMissingCameraFunctionMessage(e.FunctionType.Value));
                return;
            }

            _ = SendCameraFunctionAsync(cameraFunction, e.Camera, Logger);
        }

        public static void StopStartedApplications()
        {
            // It is waited for: LiveView stops right after this.
            Core.Services.ProcessUtils.Kill(ControlCenterPresenter.CameraProcess, Core.Services.ProcessUtils.CameraCloseTimeoutInMs);
            ControlCenterPresenter.CameraProcess = null;

            foreach (var cameraProcessInfo in Globals.CameraProcessInfo)
            {
                _ = Globals.SendMessage(cameraProcessInfo.Key, NetworkCommand.Close.ToString());
            }
            foreach (var cameraProcess in Globals.CameraProcesses)
            {
                try
                {
                    SentToClient(cameraProcess.Key, NetworkCommand.Kill, Database.Constants.CameraAppExe, cameraProcess.Value);
                }
                catch (Exception ex)
                {
                    DebugErrorBox.Show(ex);
                }
            }
            foreach (var sequenceProcess in Globals.SequenceProcesses)
            {
                _ = Globals.SendMessage(sequenceProcess.Value.SequenceSocket, NetworkCommand.Close.ToString());
            }
        }

        public static void SentToClient(string clientAddress, params object[] parameters)
        {
            try
            {
                var clientSocket = Globals.Agents[clientAddress];
                Globals.Server.SendMessageToClient(clientSocket, String.Join("|", parameters.SelectMany(p => p is IEnumerable<string> enumerable ? enumerable : new[] { p?.ToString() ?? String.Empty })), true);
            }
            catch (KeyNotFoundException ex)
            {
                ErrorBox.Show(Lng.Elem("General error"), Lng.FormattedElem("Agent '{0}' cannot be found.", args: clientAddress));
            }
            catch (Exception ex)
            {
                DebugErrorBox.Show(ex);
            }
        }

        public void AutoLogin()
        {
            var users = userRepository.SelectAll();
            var autoLoginUserName = generalOptionsRepository.Get(Setting.AutoLoginUser, String.Empty);
            if (!String.IsNullOrEmpty(autoLoginUserName))
            {
                var user = users.FirstOrDefault(u => u.Username == autoLoginUserName);
                if (user != null)
                {
                    var permissionUser = new Mtf.Permissions.Models.User<User>
                    {
                        Username = user.Username,
                        Tag = user
                    };
                    permissionSetter.SetGroups(permissionUser);
                    permissionManager.LoginWithForm(permissionUser, view.GetSelf());
                    LoadLanguage(permissionUser.Tag.Id);
                    mapLoader?.RefreshCameraPictures();
                    licensePlateMonitor?.RefreshCameras();
                    RestartMotionWatching();
                    ChangeControlsOnLogin();
                    OpenCameraAfterLogin();
                }
            }
        }

        /// <summary>
        /// Opens the camera chosen in the general options (Camera opened after login) the same way as the Control Center does,
        /// so it goes to the full screen display when ShowOnFullscreenDisplayWhenOpenedFromControlCenter is on.
        /// Nothing happens when a camera window opened from the Control Center is still running (e.g. at a new login).
        /// </summary>
        private void OpenCameraAfterLogin()
        {
            var cameraId = generalOptionsRepository.Get(Setting.CameraOpenedAfterLogin, 0);
            if (cameraId <= 0)
            {
                return;
            }

            if (IsRunning(ControlCenterPresenter.CameraProcess))
            {
                return;
            }

            var camera = cameraRepository.Select(cameraId);
            if (camera == null)
            {
                Logger.LogWarning(ApplicationManagementPermissions.Start, "The camera to open after login (id: {0}) does not exist.", cameraId);
                return;
            }

            GetControlCenter().StartCamera(camera);
        }

        private static bool IsRunning(System.Diagnostics.Process process)
        {
            try
            {
                return process != null && !process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private void ChangeControlsOnLogin()
        {
            view.TbPassword.Text = String.Empty;
            ShowUsedParts();
            Globals.ControlCenter?.SetImagesEnabledState();
        }

        private void ChangeControlsOnLogout()
        {
            view.TbUsername.Text = String.Empty;
            view.TbPassword.Text = String.Empty;
            ShowUsedParts();
            Globals.ControlCenter?.SetImagesEnabledState();
        }

        public void Logout()
        {
            Globals.Server?.SendMessageToAllClients(NetworkCommand.UserLoggedOut.ToString(), true);
            permissionManager.LogoutWithForm(view.GetSelf());
            licensePlatesForm?.Close();
            wantedPersonsForm?.Close();
            phoneCallForm?.Close();
            foreach (var simulator in Application.OpenForms.OfType<KBD300ASimulator>().ToList())
            {
                simulator.CloseAfterLogout();
            }

            ChangeControlsOnLogout();
            mapLoader?.RefreshCameraPictures();
            licensePlateMonitor?.RefreshCameras();
            RestartMotionWatching();
        }

        public void Login()
        {
            var user = PrimaryLogon();
            if (user != null)
            {
                Globals.Server?.SendMessageToAllClients($"{NetworkCommand.UserLoggedIn}|{user.Tag.Id}", true);
                permissionManager.LoginWithForm(user, view.GetSelf());
                LoadLanguage(user.Tag.Id);
                mapLoader?.RefreshCameraPictures();
                licensePlateMonitor?.RefreshCameras();
                RestartMotionWatching();
                ChangeControlsOnLogin();
                OpenCameraAfterLogin();
            }
        }

        public void ChangeEvent(UserEvent userEvent)
        {
            var user = permissionManager.CurrentUser;
            Logger.LogInfo(EventManagementPermissions.Update, "User event changed to '{0}'.", userEvent);
            PermissionSetter.ActualUserEvent = userEvent;
            permissionSetter.SetGroups(user);
            permissionManager.ApplyPermissionsOnControls(view.GetSelf());
            RestartMotionWatching();
        }

        /// <summary>Connects the keyboard at the start, and again when its port is changed in the general options.</summary>
        public void LoadKbd300A()
        {
            var comPort = generalOptionsRepository.Get(Setting.KBD300ACOMPort, String.Empty) ?? String.Empty;
            if (comPort == kbd300ACOMPort)
            {
                return;
            }

            kBD300A?.Dispose();
            kBD300A = null;
            kbd300ACOMPort = comPort;
            if (!String.IsNullOrEmpty(kbd300ACOMPort))
            {
                try
                {
                    kBD300A = new KBD300A(kbd300ACOMPort, message => Kbd300APtz.MayUse(message, HasPermission), Logger);
                    kBD300A.Connect();
                }
                catch (Exception ex)
                {
                    // It is not disposed: it goes on trying, the keyboard may be plugged in later.
                    Logger.LogException(ex, "The KBD300A keyboard could not be connected.");
                    ShowError($"{Lng.Elem(ex.Message)} ({kbd300ACOMPort})");
                }
            }
        }

        public void OpenVncClientWindow()
        {
            var connectionInfo = ShowInput("VNC server", "Enter the IP address and port to connect to the VNC server.", "192.168.0.100:10000");
            if (!String.IsNullOrWhiteSpace(connectionInfo))
            {
                var connectionInfoData = connectionInfo.Split(':');
                if (connectionInfoData.Length == 2)
                {
                    if (UInt16.TryParse(connectionInfoData[1], out var port))
                    {
                        // The LiveView agent makes a new VNC password at every start. It sends it when it registers, encrypted with
                        // the camera stream password; only if it did not (no or another camera stream password, an older agent),
                        // it has to be typed in from the console of the agent.
                        if (!Globals.AgentVncPasswords.TryGetValue(Globals.GetVncPasswordKey(connectionInfoData[0], port), out var password))
                        {
                            password = ShowPasswordInput("VNC server", "Enter the VNC password shown in the console of the LiveView agent.");
                        }
                        if (!String.IsNullOrEmpty(password))
                        {
                            ShowForm<VncClientForm>(connectionInfoData[0], port, password);
                        }
                    }
                }
            }
        }
    }
}
