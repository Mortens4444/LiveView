using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.CustomEventArgs;
using LiveView.Core.Enums.Network;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Services;
using LiveView.Services.Template;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using Mtf.Joystick;
using Mtf.LanguageService;
using Mtf.MessageBoxes;
using Mtf.Permissions.Services;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class ControlCenterPresenter : BaseDisplayPresenter
    {
        private const string StreamUrlFormatErrorMessage = "Stream URL should be in this format: '[IP address]|[Video source name]', example: '192.168.0.1|0'";
        private const string SelectDisplayFirst = "Select a display first.";
        private const string ChooseFullscreenDisplayFirst = "Choose a full screen display in the display settings, or select a display.";
        private const string NoDisplayToOpenCamera = "Enable opening cameras on the selected or on the full screen display in the general options.";

        private IControlCenterView view;
        private SequenceProcessInfo selectedSequenceProcess;

        private readonly IGridRepository gridRepository;
        private readonly IGridCameraRepository gridCameraRepository;
        private readonly ISequenceGridsRepository sequenceGridsRepository;
        private readonly ITemplateRepository templateRepository;
        private readonly TemplateStarter templateStarter;
        private readonly ISequenceRepository sequenceRepository;
        private readonly ICameraRepository cameraRepository;
        private readonly IDisplayRepository displayRepository;
        private readonly PermissionManager<User> permissionManager;
        private readonly ILogger<ControlCenter> logger;

        private static readonly List<Process> SequenceProcesses = new List<Process>();
        private static readonly object sequenceProcessesLock = new object();
        public static Process CameraProcess { get; set; }

        public ControlCenterPresenter(ControlCenterPresenterDependencies dependencies)
            : base(dependencies)
        {
            gridRepository = dependencies.GridRepository;
            sequenceGridsRepository = dependencies.SequenceGridsRepository;
            gridCameraRepository = dependencies.GridCameraRepository;
            templateRepository = dependencies.TemplateRepository;
            sequenceRepository = dependencies.SequenceRepository;
            cameraRepository = dependencies.CameraRepository;
            displayRepository = dependencies.DisplayRepository;
            permissionManager = dependencies.PermissionManager;
            logger = dependencies.Logger;
            templateStarter = new TemplateStarter(permissionManager, dependencies.AgentRepository, dependencies.TemplateProcessRepository, logger);
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IControlCenterView;
        }

        public static void CalibrateJoystick()
        {
            JoystickHandler.CalibrateJoystick();
        }

        public static void CloseFullScreenCameraApplication()
        {
            if (CameraProcess != null)
            {
                foreach (var cameraProcessInfo in Globals.CameraProcessInfo)
                {
                    if (CameraProcess == null || cameraProcessInfo.Value.ProcessId == CameraProcess.Id)
                    {
                        Globals.Server.SendMessageToClient(cameraProcessInfo.Key, NetworkCommand.Close.ToString());
                        Globals.CameraProcessInfo.TryRemove(cameraProcessInfo.Key, out _);
                        break;
                    }
                }
                ProcessUtils.Kill(CameraProcess);
                CameraProcess = null;
            }
            else
            {
                foreach (var remoteCameraProcess in Globals.CameraProcesses)
                {
                    MainPresenter.SentToClient(remoteCameraProcess.Key, NetworkCommand.Kill, Database.Constants.CameraAppExe, remoteCameraProcess.Value);
                    Globals.CameraProcesses.Remove(remoteCameraProcess.Key);
                }
            }
        }

        /// <summary>Closes one full screen camera window (the X on its display in the Control Center).</summary>
        public static void CloseFullScreenCamera(Socket cameraSocket, CameraProcessInfo cameraProcessInfo)
        {
            Globals.CameraProcessInfo.TryRemove(cameraSocket, out _);
            Globals.Server?.SendMessageToClient(cameraSocket, NetworkCommand.Close.ToString());

            var cameraProcess = CameraProcess;
            if (cameraProcess != null && cameraProcess.Id == cameraProcessInfo.ProcessId)
            {
                ProcessUtils.Kill(cameraProcess);
                CameraProcess = null;
            }
        }

        public static void CloseSequenceApplications()
        {
            lock (sequenceProcessesLock)
            {
                ProcessUtils.Kill(SequenceProcesses.ToList());
                SequenceProcesses.Clear();
            }
            foreach (var agent in Globals.Agents)
            {
                MainPresenter.SentToClient(agent.Key, NetworkCommand.KillAll, Database.Constants.SequenceExe);
            }
        }

        public static void AddSequence(Process sequenceProcess)
        {
            lock (sequenceProcessesLock)
            {
                SequenceProcesses.Add(sequenceProcess);
            }
        }

        public int RemoveSequence(int sequenceId)
        {
            lock (sequenceProcessesLock)
            {
                return SequenceProcesses.RemoveAll(sp => sp.Id == sequenceId);
            }
        }

        public void MoveToEast()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.PanToEast.ToString());
        }

        public void MoveToNorth()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.TiltToNorth.ToString());
        }

        public void MoveToNorthEast()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.PanToEastAndTiltToNorth.ToString());
        }

        public void MoveToNorthWest()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.PanToWestAndTiltToNorth.ToString());
        }

        public void MoveToPresetZero()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.MoveToPresetZero.ToString());
        }

        public void MoveToSouth()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.TiltToSouth.ToString());
        }

        public void MoveToSouthEast()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.PanToEastAndTiltToSouth.ToString());
        }

        public void MoveToSouthWest()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.PanToWestAndTiltToSouth.ToString());
        }

        public void MoveToWest()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.PanToWest.ToString());
        }

        public void PlayOrPauseSequence()
        {
            var selectedDisplay = view.CachedDisplays.FirstOrDefault(d => d.Selected);
            MainPresenter.SendMessageToSequenceOnDisplay(selectedDisplay, $"{NetworkCommand.PlayOrPauseSequence}");
        }

        public void RearrangeGrids()
        {
            var selectedDisplay = view.CachedDisplays.FirstOrDefault(d => d.Selected);
            if (selectedDisplay != null)
            {
                MainPresenter.SendMessageToSequenceOnDisplay(selectedDisplay, $"{NetworkCommand.RearrangeGrids}");
            }
            else
            {
                ShowError(SelectDisplayFirst);
            }
        }

        public void ShowNextGrid()
        {
            var selectedDisplay = view.CachedDisplays.FirstOrDefault(d => d.Selected);
            if (selectedDisplay != null)
            {
                MainPresenter.SendMessageToSequenceOnDisplay(selectedDisplay, $"{NetworkCommand.ShowNextGrid}");
            }
            else
            {
                ShowError(SelectDisplayFirst);
            }
        }

        public void ShowPreviousGrid()
        {
            var selectedDisplay = view.CachedDisplays.FirstOrDefault(d => d.Selected);
            if (selectedDisplay != null)
            {
                MainPresenter.SendMessageToSequenceOnDisplay(selectedDisplay, $"{NetworkCommand.ShowPreviousGrid}");
            }
            else
            {
                ShowError(SelectDisplayFirst);
            }
        }

        public void StopMoving()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.StopPanAndTilt.ToString());
        }

        public void StopZoom()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.StopZoom.ToString());
        }

        public void ZoomIn()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.ZoomIn.ToString());
        }

        public void ZoomOut()
        {
            MainPresenter.SendMessageToFullScreenCamera(NetworkCommand.ZoomOut.ToString());
        }

        public override void Load()
        {
            view.InitializeMouseUpdateTimer(view.PDisplayDevices);

            view.LvSequences.AddItems(sequenceRepository.SelectAll(), sequence => new ListViewItem(sequence.Name) { Tag = sequence });
            view.LvTemplates.AddItems(templateRepository.SelectAll(), template => new ListViewItem(template.TemplateName) { Tag = template });

            RefreshAgents();
        }

        public void RefreshAgents()
        {
            LoadItems();
            Globals.Agents.Changed += (object sender, DictionaryChangedEventArgs<string, Socket> e) =>
            {
                LoadItems();
            };
        }

        private void LoadItems()
        {
            if (!view.GetSelf().IsDisposed)
            {
                CameraListProvider.AddCameras(view.LvCameras, cameraRepository.SelectAll());
            }
        }

        public void SelectDisplay(Point location)
        {
            if (view.CachedDisplays == null)
            {
                return;
            }

            foreach (KeyValuePair<string, Rectangle> bounds in view.CachedBounds)
            {
                var display = view.CachedDisplays.FirstOrDefault(d => d.Id == bounds.Key);
                if (display != null)
                {
                    display.Selected = bounds.Value.Contains(location);
                }
            }
        }

        public bool StartCameraApp(Camera camera)
        {
            if (camera == null)
            {
                return false;
            }

            var description = $"camera '{camera.CameraName}' (id: {camera.Id}, full screen mode: {camera.FullscreenMode})";
            logger.LogInformation($"Opening {description} from the Control Center.");

            if (camera.FullscreenMode == CameraMode.VideoSource)
            {
                var videoCaptureSourceParts = camera.StreamUrl.Split('|');
                if (videoCaptureSourceParts.Length != 2)
                {
                    ShowError(StreamUrlFormatErrorMessage);
                    return false;
                }
                else
                {
                    var serverIp = videoCaptureSourceParts[0];
                    if (IPAddress.TryParse(serverIp, out var ipAddress))
                    {
                        var videoSource = new VideoSourceDto
                        {
                            EndPoint = $"{videoCaptureSourceParts[0]}:0",
                            Name = videoCaptureSourceParts[1]
                        };
                        return StartCameraApp(videoSource);
                    }
                    else
                    {
                        ShowError(StreamUrlFormatErrorMessage);
                        return false;
                    }
                }
            }

            var parameters = new[]
            {
                permissionManager.CurrentUser.Tag.Id.ToString(),
                camera.Id.ToString(),
                ((int)camera.FullscreenMode).ToString()
            };

            return StartCameraAppInternal(parameters, description);
        }

        public bool StartCameraApp(VideoSourceDto videoSource)
        {
            if (videoSource == null)
            {
                return false;
            }

            var parameters = new[]
            {
                permissionManager.CurrentUser.Tag.Id.ToString(),
                videoSource.Agent.ServerIp,
                videoSource.Name,
                ((int)CameraMode.VideoSource).ToString()
            };

            return StartCameraAppInternal(parameters, $"video source '{videoSource.Name}' ({videoSource.EndPoint})");
        }

        public Process StartCamera(List<string> protectedParameters)
        {
            protectedParameters.Insert(0, "0"); // Add 0 as agent Id for local agent.
            var arguments = String.Join(" ", protectedParameters);
            logger.LogInformation($"Starting {Database.Constants.CameraAppExe} with arguments: {arguments}");
            var process = AppStarter.Start(Database.Constants.CameraAppExe, arguments, logger);
            if (process != null)
            {
                WatchCameraProcess(process, arguments);
            }
            return process;
        }

        /// <summary>
        /// CameraApp shows its own errors, but they are not in this log: they are reported back (see <see cref="ChildProcessErrorReport"/>)
        /// and logged here when the process stops with an error. A crash without a report is shown here, because nobody showed it.
        /// </summary>
        private void WatchCameraProcess(Process process, string arguments)
        {
            int processId;
            try
            {
                processId = process.Id;
                process.EnableRaisingEvents = true;
            }
            catch (InvalidOperationException ex)
            {
                logger.LogError(ex, $"{Database.Constants.CameraAppExe} cannot be watched (arguments: {arguments}).");
                return;
            }

            logger.LogInformation($"{Database.Constants.CameraAppExe} started (process id: {processId}).");
            process.Exited += (sender, e) => OnCameraProcessExited(process, processId, arguments);
        }

        private void OnCameraProcessExited(Process process, int processId, string arguments)
        {
            int exitCode;
            try
            {
                exitCode = process.ExitCode;
            }
            catch (InvalidOperationException)
            {
                return;
            }

            // A window that crashed or was killed could not unregister itself: its close button must disappear from the Control Center.
            foreach (var registeredCamera in Globals.CameraProcessInfo.Where(cameraProcessInfo => cameraProcessInfo.Value.ProcessId == processId).ToList())
            {
                Globals.CameraProcessInfo.TryRemove(registeredCamera.Key, out _);
            }

            var report = ChildProcessErrorReport.TryRead(processId);
            if (report == null && (exitCode == 0 || exitCode == ChildProcessErrorReport.KilledExitCode))
            {
                logger.LogInformation($"{Database.Constants.CameraAppExe} (process id: {processId}) exited with code {exitCode}.");
                return;
            }

            logger.LogError($"{Database.Constants.CameraAppExe} (process id: {processId}, arguments: {arguments}) stopped with exit code {exitCode}.{Environment.NewLine}" +
                (report ?? "It stopped before it could report the reason."));

            if (report == null)
            {
                try
                {
                    view.InvokeAction(() => ShowError($"The camera window stopped unexpectedly (exit code: {exitCode}). See the log for details."));
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is ObjectDisposedException)
                {
                    Console.Error.WriteLine(ex);
                }
            }
        }

        private bool StartCameraAppInternal(string[] parameters, string description)
        {
            ProcessUtils.Kill(CameraProcess);
            foreach (var cameraProcess in Globals.CameraProcessInfo.Keys)
            {
                Globals.Server.SendMessageToClient(cameraProcess, $"{NetworkCommand.KillAll}|{Database.Constants.CameraAppExe}");
            }

            CameraProcess = null;

            var protectedParameters = parameters.Select(p => p.Contains(' ') ? $"\"{p}\"" : p).ToList();
            var selectedDisplay = view.CachedDisplays?.FirstOrDefault(d => d.Selected);
            if (generalOptionsRepository.Get<bool>(Setting.ShowOnSelectedDisplayWhenOpenedFromControlCenter))
            {
                if (selectedDisplay == null)
                {
                    logger.LogWarning($"The {description} is not opened: no display is selected in the Control Center.");
                    ShowError(SelectDisplayFirst);
                    return false;
                }

                var displayId = selectedDisplay.Host != null ? selectedDisplay.Id.ToString().Remove(selectedDisplay.Host) : selectedDisplay.Id.ToString();
                protectedParameters.Insert(protectedParameters.Count - 1, displayId);
                return StartCameraApp(protectedParameters, selectedDisplay, $"{description} on the selected display {selectedDisplay}");
            }

            if (!generalOptionsRepository.Get(Setting.ShowOnFullscreenDisplayWhenOpenedFromControlCenter, true))
            {
                logger.LogWarning($"The {description} is not opened: neither '{Setting.ShowOnSelectedDisplayWhenOpenedFromControlCenter}' nor '{Setting.ShowOnFullscreenDisplayWhenOpenedFromControlCenter}' is enabled in the general options.");
                ShowError(NoDisplayToOpenCamera);
                return false;
            }

            if (selectedDisplay?.AgentId != null)
            {
                // The agent opens it on the full screen display of its own machine.
                return StartCameraApp(protectedParameters, selectedDisplay, $"{description} on the full screen display of the agent");
            }

            // The display id is always passed to CameraApp, because in in-memory mode it cannot see the display settings of LiveView.
            var fullscreenDisplay = displayRepository.GetFullscreenDisplay();
            if (fullscreenDisplay != null)
            {
                protectedParameters.Insert(protectedParameters.Count - 1, fullscreenDisplay.Id.ToString());
                return StartCameraApp(protectedParameters, null, $"{description} on the full screen display {fullscreenDisplay.SziltechId} ({fullscreenDisplay.Id})");
            }

            if (selectedDisplay != null)
            {
                protectedParameters.Insert(protectedParameters.Count - 1, selectedDisplay.GetId().ToString());
                return StartCameraApp(protectedParameters, null, $"{description} on the selected display {selectedDisplay} (no full screen display is chosen)");
            }

            logger.LogWarning($"The {description} is not opened: no full screen display is chosen and no display is selected in the Control Center.");
            ShowError(ChooseFullscreenDisplayFirst);
            return false;
        }

        private bool StartCameraApp(List<string> protectedParameters, Core.Dto.DisplayDto agentDisplay, string description)
        {
            if (agentDisplay?.AgentId != null)
            {
                logger.LogInformation($"Opening {description} by the agent {agentDisplay.AgentHostInfo}.");
                MainPresenter.SentToClient(agentDisplay.AgentHostInfo, Database.Constants.CameraAppExe, agentDisplay.AgentId, protectedParameters.ToArray());
                return true;
            }

            logger.LogInformation($"Opening {description}.");
            CameraProcess = StartCamera(protectedParameters);
            return CameraProcess != null;
        }

        public Process StartSequence(long sequenceId, string selectedDisplayId, bool isMdi)
        {
            CloseSequenceOnDisplay(selectedDisplayId);
            return AppStarter.Start(Database.Constants.SequenceExe, $"0 {permissionManager.CurrentUser?.Tag.Id ?? 0} {sequenceId} {selectedDisplayId} {isMdi}", logger); // Add 0 as agent Id for local agent.
        }

        public bool StartSequenceApp(Database.Models.Sequence sequence)
        {
            var selectedDisplay = view.CachedDisplays?.FirstOrDefault(d => d.Selected);
            if (selectedDisplay != null)
            {
                var isMdi = generalOptionsRepository.Get(Setting.StartSequenceAsAnMdiParent, true);
                if (selectedDisplay.AgentId == null)
                {
                    AddSequence(StartSequence(sequence.Id, selectedDisplay.Id, isMdi));
                }
                else
                {
                    MainPresenter.SentToClient(selectedDisplay.AgentHostInfo, NetworkCommand.KillOnDisplay, Database.Constants.SequenceExe, selectedDisplay.GetId());
                    MainPresenter.SentToClient(selectedDisplay.AgentHostInfo, Database.Constants.SequenceExe, selectedDisplay.AgentId, permissionManager.CurrentUser.Tag.Id, sequence.Id, selectedDisplay.Id.Remove(selectedDisplay.AgentHostInfo), isMdi);
                }
                return true;
            }
            else
            {
                ShowError(SelectDisplayFirst);
                return false;
            }
        }

        public void CloseSequenceOnDisplay(string displayId)
        {
            var keysToRemove = Globals.SequenceProcesses
                .Where(sp => sp.Value.GetDisplayId() == displayId)
                .Select(sp => sp.Key)
                .ToList();

            foreach (var key in keysToRemove)
            {
                if (Globals.SequenceProcesses.TryRemove(key, out var sequenceProcess))
                {
                    Globals.Server.SendMessageToClient(sequenceProcess.SequenceSocket, NetworkCommand.Close.ToString(), true);
                }
            }
        }


        public void StartTemplate(Template template)
        {
            templateStarter.StartTemplate(template);
        }

        public void ShowSequenceProcessData(SequenceProcessInfo sequenceProcess)
        {
            try
            {
                if (sequenceProcess == null)
                {
                    selectedSequenceProcess = null;
                    view.LblSequenceName.Text = String.Empty;
                    view.LblGridName.Text = String.Empty;
                    view.LblNumberOfCameras.Text = String.Empty;
                    view.LblSecondsLeft.Text = String.Empty;
                    view.LblGridNumber.Text = String.Empty;
                    return;
                }

                if (selectedSequenceProcess != sequenceProcess && sequenceProcess.SequenceId.HasValue)
                {
                    selectedSequenceProcess = sequenceProcess;
                    var sequence = sequenceRepository.Select(selectedSequenceProcess.SequenceId.Value);
                    if (sequence != null)
                    {
                        var gridsInSequence = sequenceGridsRepository.SelectWhere(new { SequenceId = sequence.Id });
                        if (gridsInSequence.Count == 0)
                        {
                            view.LblGridName.Text = $"{Lng.Elem("Grid name")}: N/A";
                            view.LblNumberOfCameras.Text = $"{Lng.Elem("Number of cameras")}: 0/0";
                            view.LblGridNumber.Text = "0/0";
                            view.LblSecondsLeft.Text = Lng.Elem("No grids in sequence.");
                        }
                        else if (gridsInSequence.Count == 1)
                        {
                            var grid = gridRepository.Select(gridsInSequence.Single().GridId);
                            var gridCameras = gridCameraRepository.SelectWhere(new { GridId = grid.Id });
                            view.LblGridName.Text = $"{Lng.Elem("Grid name")}: {grid.Name}";
                            view.LblNumberOfCameras.Text = $"{Lng.Elem("Number of cameras")}: {gridCameras.Count}/{gridCameras.Count}";
                            view.LblGridNumber.Text = "1/1";
                            view.LblSecondsLeft.Text = Lng.Elem("Continuous playing.");
                        }

                        view.LblSequenceName.Text = $"{Lng.Elem("Sequence name")}: {sequence.Name}";
                    }
                }
            }
            catch (InvalidOperationException ex)
            {
                DebugErrorBox.Show(ex);
            }
        }

        public void ShowGridInfo(int gridId, string secondsLeft)
        {
            if (selectedSequenceProcess == null || !selectedSequenceProcess.SequenceId.HasValue)
            {
                return;
            }

            var grid = gridRepository.Select(gridId);
            var sequence = sequenceRepository.Select(selectedSequenceProcess.SequenceId.Value);
            var gridsInSequence = sequenceGridsRepository.SelectWhere(new { SequenceId = sequence.Id });
            var gridCameras = gridCameraRepository.SelectWhere(new { GridId = grid.Id });
            var allCameraCount = sequenceRepository.SelectCameraCount(selectedSequenceProcess.SequenceId.Value);

            try
            {
                view.InvokeAction(() =>
                {
                    view.LblGridName.Text = $"{Lng.Elem("Grid name")}: {grid.Name}";
                    view.LblNumberOfCameras.Text = $"{Lng.Elem("Number of cameras")}: {gridCameras.Count}/{allCameraCount}";
                    view.LblGridNumber.Text = $"1/{gridsInSequence.Count}";
                    view.LblSecondsLeft.Text = secondsLeft == "Paused" ? Lng.Elem("Continuous playing.") : secondsLeft.ToString();
                });
            }
            catch (InvalidOperationException ex)
            {
                DebugErrorBox.Show(ex);
            }
        }
    }
}
