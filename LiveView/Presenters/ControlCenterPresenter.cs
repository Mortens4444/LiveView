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
        private const string OpenCameraFirst = "Open a camera in full screen first: these buttons move that one.";
        private const string ChooseFullscreenDisplayFirst = "Choose a full screen display in the display settings, or select a display.";
        private const string NoDisplayToOpenCamera = "Enable opening cameras on the selected or on the full screen display in the general options.";

        private IControlCenterView view;
        private SequenceProcessInfo selectedSequenceProcess;
        private ShownGridInfo shownGridInfo;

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
        private readonly CameraProcessStarter cameraProcessStarter;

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
            cameraProcessStarter = new CameraProcessStarter(() => permissionManager.CurrentUser?.Tag.Id, ShowErrorOfCameraProcess, logger);
        }

        private void ShowErrorOfCameraProcess(string message)
        {
            try
            {
                view.InvokeAction(() => ShowError(message));
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is ObjectDisposedException)
            {
                Console.Error.WriteLine(ex); // The Control Center has been closed. The error is in the log.
            }
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IControlCenterView;
        }

        public static void CloseFullScreenCameraApplication()
        {
            if (CameraProcess != null)
            {
                foreach (var cameraProcessInfo in Globals.CameraProcessInfo)
                {
                    if (CameraProcess == null || cameraProcessInfo.Value.ProcessId == CameraProcess.Id)
                    {
                        _ = Globals.SendMessage(cameraProcessInfo.Key, NetworkCommand.Close.ToString());
                        Globals.CameraProcessInfo.TryRemove(cameraProcessInfo.Key, out _);
                        break;
                    }
                }
                _ = ProcessUtils.CloseCameraAsync(CameraProcess);
                CameraProcess = null;
            }
            else
            {
                foreach (var remoteCameraProcess in Globals.CameraProcesses)
                {
                    MainPresenter.SentToClient(remoteCameraProcess.Key, NetworkCommand.Kill, Database.Constants.CameraAppExe, remoteCameraProcess.Value);
                    Globals.CameraProcesses.TryRemove(remoteCameraProcess.Key, out _);
                }
            }
        }

        /// <summary>Closes one full screen camera window (the X on its display in the Control Center).</summary>
        public static void CloseFullScreenCamera(Socket cameraSocket, CameraProcessInfo cameraProcessInfo)
        {
            Globals.CameraProcessInfo.TryRemove(cameraSocket, out _);
            _ = Globals.SendMessage(cameraSocket, NetworkCommand.Close.ToString());

            var cameraProcess = CameraProcess;
            if (cameraProcess != null && cameraProcess.Id == cameraProcessInfo.ProcessId)
            {
                _ = ProcessUtils.CloseCameraAsync(cameraProcess);
                CameraProcess = null;
            }
        }

        /// <summary>
        /// Closes a sequence on purpose. LiveView forgets it first: a registered sequence whose process stops is started again (see the
        /// monitoring of <see cref="MainPresenter"/>).
        /// </summary>
        public static void CloseSequence(string sequenceKey)
        {
            if (Globals.SequenceProcesses.TryRemove(sequenceKey, out var sequenceProcess))
            {
                _ = Globals.SendMessage(sequenceProcess.SequenceSocket, NetworkCommand.Close.ToString());
            }
        }

        public static void CloseSequenceApplications()
        {
            foreach (var sequenceKey in Globals.SequenceProcesses.Keys)
            {
                CloseSequence(sequenceKey);
            }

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

        /// <param name="sequenceProcess">Null when it could not be started.</param>
        public static void AddSequence(Process sequenceProcess)
        {
            if (sequenceProcess == null)
            {
                return;
            }

            lock (sequenceProcessesLock)
            {
                SequenceProcesses.Add(sequenceProcess);
            }
        }

        public static int RemoveSequence(int processId)
        {
            lock (sequenceProcessesLock)
            {
                return SequenceProcesses.RemoveAll(sp => sp.Id == processId);
            }
        }

        private void MoveFullScreenCamera(NetworkCommand command)
        {
            if (!MainPresenter.SendToFullScreenCamera(command.ToString()))
            {
                ShowError(OpenCameraFirst);
            }
        }

        public void MoveToEast()
        {
            MoveFullScreenCamera(NetworkCommand.PanToEast);
        }

        public void MoveToNorth()
        {
            MoveFullScreenCamera(NetworkCommand.TiltToNorth);
        }

        public void MoveToNorthEast()
        {
            MoveFullScreenCamera(NetworkCommand.PanToEastAndTiltToNorth);
        }

        public void MoveToNorthWest()
        {
            MoveFullScreenCamera(NetworkCommand.PanToWestAndTiltToNorth);
        }

        public void MoveToPresetZero()
        {
            MoveFullScreenCamera(NetworkCommand.MoveToPresetZero);
        }

        public void MoveToSouth()
        {
            MoveFullScreenCamera(NetworkCommand.TiltToSouth);
        }

        public void MoveToSouthEast()
        {
            MoveFullScreenCamera(NetworkCommand.PanToEastAndTiltToSouth);
        }

        public void MoveToSouthWest()
        {
            MoveFullScreenCamera(NetworkCommand.PanToWestAndTiltToSouth);
        }

        public void MoveToWest()
        {
            MoveFullScreenCamera(NetworkCommand.PanToWest);
        }

        public void PlayOrPauseSequence()
        {
            var selectedDisplay = view.CachedDisplays?.FirstOrDefault(d => d.Selected);
            if (selectedDisplay != null)
            {
                MainPresenter.SendMessageToSequenceOnDisplay(selectedDisplay, $"{NetworkCommand.PlayOrPauseSequence}");
            }
            else
            {
                ShowError(SelectDisplayFirst);
            }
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
            MoveFullScreenCamera(NetworkCommand.ZoomIn);
        }

        public void ZoomOut()
        {
            MoveFullScreenCamera(NetworkCommand.ZoomOut);
        }

        public override void Load()
        {
            view.InitializeMouseUpdateTimer(view.PDisplayDevices);

            view.SectionHeights = generalOptionsRepository.Get(Setting.ControlCenterSectionHeights, String.Empty);
            LoadLists();

            // Load runs twice for the first Control Center (see MainPresenter), and a new Control Center is opened at every login.
            Globals.SequencesOrTemplatesChanged -= SequencesOrTemplates_Changed;
            Globals.SequencesOrTemplatesChanged += SequencesOrTemplates_Changed;
            view.GetSelf().Disposed += (sender, e) => Globals.SequencesOrTemplatesChanged -= SequencesOrTemplates_Changed;

            RefreshAgents();
        }

        private void LoadLists()
        {
            var sequences = sequenceRepository.SelectAll();
            var templates = templateRepository.SelectAll();
            view.LvSequences.AddItems(sequences, sequence => new ListViewItem(sequence.Name) { Tag = sequence });
            view.LvTemplates.AddItems(templates, template => new ListViewItem(template.TemplateName) { Tag = template });
            view.ShowLists(sequences.Count > 0, templates.Count > 0);
        }

        private void SequencesOrTemplates_Changed(object sender, EventArgs e)
        {
            view.InvokeAction(LoadLists);
        }

        public void SaveSectionHeights()
        {
            generalOptionsRepository.Set(Setting.ControlCenterSectionHeights, view.SectionHeights);
        }

        /// <summary>At the next start of LiveView the Control Center is opened only when it is open now.</summary>
        public void SaveIsOpen(bool isOpen)
        {
            generalOptionsRepository.Set(Setting.ControlCenterIsOpen, isOpen);
        }

        public void RefreshAgents()
        {
            LoadItems();

            // Load runs twice for the first Control Center (see MainPresenter), and a new Control Center is opened at every login.
            Globals.Agents.Changed -= Agents_Changed;
            Globals.Agents.Changed += Agents_Changed;
            view.GetSelf().Disposed += (sender, e) => Globals.Agents.Changed -= Agents_Changed;
        }

        private void Agents_Changed(object sender, DictionaryChangedEventArgs<string, Socket> e)
        {
            LoadItems();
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

        private bool StartCameraAppInternal(string[] parameters, string description)
        {
            _ = ProcessUtils.CloseCameraAsync(CameraProcess);
            foreach (var cameraProcess in Globals.CameraProcessInfo.Keys)
            {
                _ = Globals.SendMessage(cameraProcess, $"{NetworkCommand.KillAll}|{Database.Constants.CameraAppExe}");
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
            CameraProcess = cameraProcessStarter.Start($"0 {String.Join(" ", protectedParameters)}"); // 0 is the agent id of this machine.
            return CameraProcess != null;
        }

        public static Process StartSequence(long sequenceId, string selectedDisplayId, bool isMdi, long userId, ILogger logger)
        {
            CloseSequenceOnDisplay(selectedDisplayId);
            return AppStarter.Start(Database.Constants.SequenceExe, $"0 {userId} {sequenceId} {selectedDisplayId} {isMdi}", logger); // Add 0 as agent Id for local agent.
        }

        public bool StartSequenceApp(Database.Models.Sequence sequence)
        {
            var selectedDisplay = view.CachedDisplays?.FirstOrDefault(d => d.Selected);
            if (selectedDisplay != null)
            {
                var isMdi = generalOptionsRepository.Get(Setting.StartSequenceAsAnMdiParent, true);
                if (selectedDisplay.AgentId == null)
                {
                    AddSequence(StartSequence(sequence.Id, selectedDisplay.Id, isMdi, permissionManager.CurrentUser?.Tag.Id ?? 0, logger));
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

        public static void CloseSequenceOnDisplay(string displayId)
        {
            var keysToRemove = Globals.SequenceProcesses
                .Where(sp => sp.Value.GetDisplayId() == displayId)
                .Select(sp => sp.Key)
                .ToList();

            foreach (var key in keysToRemove)
            {
                CloseSequence(key);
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
                view.ShowActiveSequence(sequenceProcess != null);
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

        /// <summary>The place of the grid in the sequence, from 1.</summary>
        public static int GetGridNumber(IEnumerable<SequenceGrid> gridsInSequence, int gridId)
        {
            return gridsInSequence.OrderBy(sequenceGrid => sequenceGrid.Number).ToList().FindIndex(sequenceGrid => sequenceGrid.GridId == gridId) + 1;
        }

        /// <param name="sequenceSocket">The connection of the sequence that shows the grid: the others (on the other displays) are not shown here.</param>
        public void ShowGridInfo(Socket sequenceSocket, int gridId, string secondsLeft)
        {
            var sequenceProcess = selectedSequenceProcess;
            if (sequenceProcess?.SequenceId == null || sequenceProcess.SequenceSocket != sequenceSocket)
            {
                return;
            }

            // A sequence sends the seconds ten times a second: the database is read only when it shows another grid.
            var gridInfo = shownGridInfo;
            if (gridInfo == null || gridInfo.SequenceProcess != sequenceProcess || gridInfo.GridId != gridId)
            {
                gridInfo = ReadGridInfo(sequenceProcess, gridId);
                if (gridInfo == null)
                {
                    return; // Deleted while the sequence is running.
                }
                shownGridInfo = gridInfo;
            }

            try
            {
                view.InvokeAction(() =>
                {
                    view.LblGridName.Text = gridInfo.GridName;
                    view.LblNumberOfCameras.Text = gridInfo.NumberOfCameras;
                    view.LblGridNumber.Text = gridInfo.GridNumber;
                    view.LblSecondsLeft.Text = secondsLeft == "Paused" ? Lng.Elem("Paused") : secondsLeft;
                });
            }
            catch (InvalidOperationException ex)
            {
                DebugErrorBox.Show(ex);
            }
        }

        private ShownGridInfo ReadGridInfo(SequenceProcessInfo sequenceProcess, int gridId)
        {
            var grid = gridRepository.Select(gridId);
            var sequence = sequenceRepository.Select(sequenceProcess.SequenceId.Value);
            if (grid == null || sequence == null)
            {
                return null;
            }

            var gridsInSequence = sequenceGridsRepository.SelectWhere(new { SequenceId = sequence.Id });
            var gridCameras = gridCameraRepository.SelectWhere(new { GridId = grid.Id });
            var allCameraCount = sequenceRepository.SelectCameraCount(sequence.Id);
            return new ShownGridInfo(sequenceProcess, gridId, $"{Lng.Elem("Grid name")}: {grid.Name}",
                $"{Lng.Elem("Number of cameras")}: {gridCameras.Count}/{allCameraCount}",
                $"{GetGridNumber(gridsInSequence, gridId)}/{gridsInSequence.Count}");
        }

        private sealed record ShownGridInfo(SequenceProcessInfo SequenceProcess, int GridId, string GridName, string NumberOfCameras, string GridNumber);
    }
}
