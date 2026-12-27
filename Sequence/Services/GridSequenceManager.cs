using CameraForms.Dto;
using CameraForms.Interfaces;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.Dto;
using LiveView.Core.Enums.Display;
using LiveView.Core.Enums.Network;
using LiveView.Core.Enums.Window;
using LiveView.Core.Services;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.MessageBoxes;
using Mtf.Network;
using Mtf.Permissions.Services;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Sequence.Services
{
    public class GridSequenceManager : IDisposable
    {
        private readonly Dictionary<long, List<Form>> cameraForms = new Dictionary<long, List<Form>>();
        private readonly Dictionary<long, List<Process>> processes = new Dictionary<long, List<Process>>();

        private readonly ReadOnlyCollection<VideoServer> videoServers;
        private readonly ReadOnlyCollection<Camera> allCameras;
        private readonly ReadOnlyCollection<GridCamera> gridCameras;
        private readonly Form parentForm;
        private readonly DisplayDto display;
        private readonly ILogger<GridSequenceManager> logger;
        private readonly PermissionManager<User> permissionManager;
        private readonly IAgentRepository agentRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly IGeneralOptionsRepository generalOptionsRepository;
        private readonly ISequenceRepository sequenceRepository;
        private readonly ISequenceGridsRepository sequenceGridsRepository;
        private readonly IGridRepository gridRepository;

        private readonly bool isMdi;
        private readonly Client client;
        private readonly CameraWindowBuilder cameraWindowBuilder;

        private List<(Grid grid, SequenceGrid gridInSequence)> sequenceGrids;
        private CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
        private int currentGridIndex;
        private int disposed;
        private bool showNextGrid, showPreviousGrid;

        public bool IsPaused { get; private set; }

        public bool Invalid { get; private set; }

        public GridSequenceManager(PermissionManager<User> permissionManager,
            ISequenceRepository sequenceRepository,
            ISequenceGridsRepository sequenceGridsRepository,
            IGridRepository gridRepository,
            IAgentRepository agentRepository,
            IVideoSourceRepository videoSourceRepository,
            IVideoServerRepository videoServerRepository,
            ICameraRepository cameraRepository,
            ICameraPermissionRepository cameraPermissionRepository,
            IPermissionRepository permissionRepository,
            IOperationRepository operationRepository,
            IGroupMembersRepository groupMembersRepository,
            ICameraFunctionRepository cameraFunctionRepository,
            IGridCameraRepository gridCameraRepository,
            IPersonalOptionsRepository personalOptionsRepository,
            IGeneralOptionsRepository generalOptionsRepository,
            ILogger<GridSequenceManager> logger,
            ICameraRegister cameraRegister,
            Client client, Form parentForm, DisplayDto display, bool isMdi)
        {
            this.client = client;
            this.parentForm = parentForm;
            this.display = display;
            this.isMdi = isMdi;
            //this.isMdi = false;

            this.permissionManager = permissionManager;
            this.agentRepository = agentRepository;
            this.videoSourceRepository = videoSourceRepository;
            this.sequenceRepository = sequenceRepository;
            this.sequenceGridsRepository = sequenceGridsRepository;
            this.gridRepository = gridRepository;
            this.generalOptionsRepository = generalOptionsRepository;
            this.logger = logger;

            videoServers = videoServerRepository?.SelectAll() ?? throw new ArgumentNullException(nameof(videoServerRepository));
            allCameras = cameraRepository?.SelectAll() ?? throw new ArgumentNullException(nameof(cameraRepository));
            gridCameras = gridCameraRepository?.SelectAll() ?? throw new ArgumentNullException(nameof(gridCameraRepository));

            cameraWindowBuilder = new CameraWindowBuilder(permissionManager, logger, agentRepository, cameraRepository, cameraPermissionRepository,
                permissionRepository, operationRepository, cameraFunctionRepository, personalOptionsRepository,
                groupMembersRepository, videoSourceRepository, generalOptionsRepository, cameraRegister);
        }

        public async Task StartSequenceAsync(int sequenceId)
        {
            var sequence = sequenceRepository.Select(sequenceId);
            if (sequence == null)
            {
                Invalid = true;
                return;
            }

            var gridsInSequence = sequenceGridsRepository.SelectWhere(new { SequenceId = sequenceId });
            var grids = gridRepository.SelectAll()
                .SelectMany(grid => gridsInSequence
                .Where(gridInSequence => gridInSequence.GridId == grid.Id)
                .Select(gridInSequence => (grid, gridInSequence)))
                .OrderBy(gridInSequence => gridInSequence.gridInSequence.Number)
                .ToList();

            if (grids.Count > 1)
            {
                sequenceGrids = grids;
                await Task.Run(() => ShowGridsAsync()).ConfigureAwait(true);
            }
            else if (grids.Count == 1)
            {
                var gridCameras = GetCameras(grids[0]);
                await ShowGridAsync(grids[0], gridCameras).ConfigureAwait(true);
            }
            else
            {
                ErrorBox.Show(Lng.Elem("General error"), Lng.Elem("No grids in sequence."));
            }
        }

        ~GridSequenceManager()
        {
            Dispose(false);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0 && disposing)
            {
                cancellationTokenSource?.Dispose();
                cancellationTokenSource = null;
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        private void HideCameraWindows(long gridId)
        {
            if (isMdi)
            {
                if (cameraForms.TryGetValue(gridId, out var value))
                {
                    FormUtils.HideMdiChildForms(parentForm, value);
                }
            }
            else
            {
                if (processes.TryGetValue(gridId, out var value))
                {
                    ProcessUtils.ChangeExternalProcessesVisibility(value, CmdShow.Hide);
                }
            }
        }

        private async Task<List<Form>> ShowGridInWindowAsync((Grid grid, SequenceGrid gridInSequence) gridInSequence, List<CameraInfo> gridCameras)
        {
            var tasks = gridCameras.Select(camera => Task.Run(() =>
            {
                Form form = null;
                parentForm.InvokeIfRequired(() => form = cameraWindowBuilder.ShowVideoWindow(display, parentForm, camera, gridInSequence, cancellationTokenSource));
                return form;
            })).ToList();

            var forms = await Task.WhenAll(tasks).ConfigureAwait(false);
            return forms.Where(form => form != null).ToList();
        }

        private async Task<List<Process>> ShowGridOnScreenAsync((Grid grid, SequenceGrid gridInSequence) gridInSequence)
        {
            var cameras = GetCameras(gridInSequence);

            var tasks = cameras.Select(camera => Task.Run(() =>
            {
                var rectangle = GridCameraLayoutService.Get(display, gridInSequence.grid, camera.GridCamera, LocationType.Screen);
                var cameraId = camera is VideoCaptureSourceCameraInfo videoCaptureSourceCameraInfo ? $"{videoCaptureSourceCameraInfo.ServerIp} {videoCaptureSourceCameraInfo.VideoSourceName}" : camera.GridCamera.CameraId?.ToString(CultureInfo.InvariantCulture) ?? "0";
                // The first argument is the agent (0: this computer); without it CameraApp did not recognize the arguments.
                return AppStarter.Start(Database.Constants.CameraAppExe, $"0 {permissionManager.CurrentUser?.Tag.Id ?? 0} {cameraId} {rectangle.Left} {rectangle.Top} {rectangle.Width} {rectangle.Height} {(int)camera.GridCamera.CameraMode}", logger);
            })).ToList();

            var results = await Task.WhenAll(tasks).ConfigureAwait(false);
            return results.Where(process => process != null).ToList();
        }

        private async Task WaitWithCancellationAsync((Grid grid, SequenceGrid gridInSequence) gridInfo, int checkInterval = 100)
        {
            long millisecondsDelay = gridInfo.gridInSequence.TimeToShow * 1000;
            var elapsedMilliseconds = 0L;
            var lastCheck = Environment.TickCount64;

            while ((elapsedMilliseconds < millisecondsDelay || IsPaused) && !(showPreviousGrid || showNextGrid))
            {
                var secondsLeft = Math.Max(0, (millisecondsDelay - elapsedMilliseconds) / 1000);
                var secondsLeftStr = IsPaused ? "Paused" : secondsLeft.ToString(CultureInfo.InvariantCulture);
                if (client != null)
                {
                    await client.SendAsync($"{NetworkCommand.SecondsLeftFromGrid}|{gridInfo.grid.Id}|{secondsLeftStr}", true).ConfigureAwait(false);
                }
                if (cancellationTokenSource.Token.IsCancellationRequested)
                {
                    break;
                }
                await Task.Delay(checkInterval, CancellationToken.None).ConfigureAwait(false);

                // The time does not pass while the sequence is paused: the grid stays for the rest of its time afterwards.
                var now = Environment.TickCount64;
                if (!IsPaused)
                {
                    elapsedMilliseconds += now - lastCheck;
                }
                lastCheck = now;
            }
        }

        private async Task ShowGridAsync((Grid grid, SequenceGrid gridInSequence) grid, List<CameraInfo> gridCameras)
        {
            if (cancellationTokenSource.Token.IsCancellationRequested)
            {
                return;
            }
            if (isMdi)
            {
                if (cameraForms.TryGetValue(grid.grid.Id, out var value))
                {
                    FormUtils.ShowMdiChildForms(parentForm, value);
                }
                else
                {
                    cameraForms[grid.grid.Id] = await ShowGridInWindowAsync(grid, gridCameras).ConfigureAwait(false);
                }
            }
            else
            {
                if (processes.TryGetValue(grid.grid.Id, out var value))
                {
                    ProcessUtils.ChangeExternalProcessesVisibility(value, CmdShow.Show);
                }
                else
                {
                    processes[grid.grid.Id] = await ShowGridOnScreenAsync(grid).ConfigureAwait(false);
                }
            }
        }

        private List<CameraInfo> GetCameras((Grid grid, SequenceGrid gridInSequence) grid)
        {
            return gridCameras
                .Where(gc => gc.GridId == grid.grid.Id)
                .Select(gridCamera =>
                {
                    var camera = allCameras.FirstOrDefault(c => c.Id == gridCamera.CameraId);
                    var videoSourceInfo = videoSourceRepository.SelectVideoSourceInfo(camera == null ? gridCamera.VideoSourceId : camera.VideoSourceId);
                    return CameraInfoBuilder.GetCameraInfo(videoServers, gridCamera, camera, videoSourceInfo);
                })
                .Where(cameraInfo => cameraInfo != null) // An empty cell, e.g. its camera has been deleted.
                .ToList();
        }

        public void StopGridSequence()
        {
            cancellationTokenSource.Cancel();
        }

        public void ShowNextGrid()
        {
            showNextGrid = true;
        }

        public void ShowPreviousGrid()
        {
            showPreviousGrid = true;
        }

        public void ChangeIsPausedState()
        {
            IsPaused = !IsPaused;
        }

        private async Task ShowGridsAsync()
        {
            try
            {
                while (!cancellationTokenSource.Token.IsCancellationRequested)
                {
                    var gridInfo = sequenceGrids[currentGridIndex];
                    var gridCameras = GetCameras(gridInfo);

                    await ShowGridAsync(gridInfo, gridCameras).ConfigureAwait(false);
                    parentForm.ResumeLayout();
                    await WaitWithCancellationAsync(gridInfo).ConfigureAwait(false);
                    parentForm.SuspendLayout();
                    HideCameraWindows(gridInfo.grid.Id);
                    currentGridIndex = GetFollowingGridIndex();
                }
            }
            catch (TaskCanceledException)
            {
            }
        }

        /// <summary>The grid to show after the current one: the previous one if it was requested, otherwise the next one (requested, or its time has come).</summary>
        private int GetFollowingGridIndex()
        {
            var step = showPreviousGrid ? -1 : 1;
            showPreviousGrid = false;
            showNextGrid = false;
            return (currentGridIndex + step + sequenceGrids.Count) % sequenceGrids.Count;
        }

        public async Task DisposeCameraWindowsAsync()
        {
            await cancellationTokenSource.CancelAsync().ConfigureAwait(false);
            await Task.Delay(0).ConfigureAwait(false);

            if (isMdi)
            {
                FormUtils.DisposeMdiChildForms(parentForm, cameraForms.Values.SelectMany(forms => forms).ToList());
            }
            ProcessUtils.Kill(processes.Values.SelectMany(windows => windows).ToList());
        }
    }
}
