using CameraForms.Dto;
using CameraForms.Extensions;
using CameraForms.Interfaces;
using CameraForms.Services;
using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services;
using LiveView.Core.Dependencies;
using LiveView.Core.Dto;
using LiveView.Core.Extensions;
using LiveView.Core.Services;
using LiveView.Core.Services.Pipe;
using Microsoft.Extensions.DependencyInjection;
using Mtf.Controls.Enums;
using Mtf.MessageBoxes;
using Mtf.Permissions.Services;
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace CameraForms.Forms
{
    public partial class VlcCameraWindow : Form
    {
        private readonly KBD300ASimulatorServer kBD300ASimulatorServer;
        private int onExit;
        private readonly PermissionManager<User> permissionManager;
        private readonly IPersonalOptionsRepository personalOptionsRepository;
        private readonly ICameraFunctionRepository cameraFunctionRepository;
        private readonly PermissionSetter permissionSetter;
        private readonly Camera camera;
        private readonly GridCamera gridCamera;
        private readonly string url;
        private readonly ICameraRegister cameraRegister;

        private Rectangle rectangle;
        private PermissionMonitor permissionMonitor;
        private FullScreenCameraMessageHandler fullScreenCameraMessageHandler;

        public VlcCameraWindow(PermissionManager<User> permissionManager, ICameraRepository cameraRepository,
            ICameraPermissionRepository cameraPermissionRepository, IPermissionRepository permissionRepository,
            IOperationRepository operationRepository, IGroupMembersRepository groupMembersRepository,
            ICameraFunctionRepository cameraFunctionRepository, IPersonalOptionsRepository personalOptionsRepository,
            string url, Rectangle rectangle, GridCamera gridCamera)
        {
            InitializeComponent();
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();

            this.url = url;
            this.rectangle = rectangle;
            this.permissionManager = permissionManager;
            this.cameraFunctionRepository = cameraFunctionRepository;
            this.personalOptionsRepository = personalOptionsRepository;
            this.gridCamera = gridCamera;

            permissionSetter = new PermissionSetter(new PermissionSetterDependencies(cameraRepository,
                cameraPermissionRepository, permissionRepository, operationRepository, groupMembersRepository));
            permissionSetter.SetGroups(permissionManager.CurrentUser);

            camera = cameraRepository.Select(gridCamera);

            if (gridCamera?.Frame ?? false)
            {
                FormBorderStyle = FormBorderStyle.FixedSingle;
            }
        }

        public VlcCameraWindow(CameraLaunchContext cameraLaunchContext)
        {
            if (cameraLaunchContext == null)
            {
                throw new ArgumentNullException(nameof(cameraLaunchContext));
            }

            InitializeComponent();
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();

            kBD300ASimulatorServer = new KBD300ASimulatorServer();

            var cameraRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<ICameraRepository>();
            var permission = cameraLaunchContext.CreatePermission(this);
            permissionManager = permission.Item1;
            permissionSetter = permission.Item2;
            gridCamera = cameraLaunchContext.GetOsd();

            camera = cameraRepository.Select(cameraLaunchContext.CameraId);
            cameraFunctionRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<ICameraFunctionRepository>();
            personalOptionsRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<IPersonalOptionsRepository>();
            var display = cameraLaunchContext.GetDisplay();
            rectangle = display?.Bounds ?? cameraLaunchContext.Rectangle;
            cameraRegister = cameraLaunchContext.ServiceProvider.GetRequiredService<ICameraRegister>();

            SetupFullscreenPtz(cameraLaunchContext.UserId, camera, display);
            url = camera.StreamUrl;
        }

        private void SetupFullscreenPtz(long userId, Camera camera, DisplayDto display)
        {
            // Without a display the camera is in a grid cell of a Sequence, see CameraLaunchContext.IsInRectangle.
            if (display != null)
            {
                fullScreenCameraMessageHandler = new FullScreenCameraMessageHandler(userId, camera.Id, camera, this, display, CameraMode.Vlc, cameraFunctionRepository, cameraRegister);
                kBD300ASimulatorServer.StartPipeServerAsync(Database.Constants.PipeServerName, camera.Id, fullScreenCameraMessageHandler.ExecuteKbd300AMessage);
            }

            Console.CancelKeyPress += (sender, e) => OnExit();
            Application.ApplicationExit += (sender, e) => OnExit();
            AppDomain.CurrentDomain.ProcessExit += (sender, e) => OnExit();
        }

        private void VlcCameraWindow_Load(object sender, EventArgs e)
        {
            this.SetFormRegion(rectangle);
        }

        private void VlcCameraWindow_Shown(object sender, EventArgs e)
        {
            if (!permissionManager.HasCamera(camera))
            {
                return;
            }

            Initialize();

            if (permissionManager.HasCameraPermission(camera, vlcWindow))
            {
                vlcWindow.Start(CameraUrl.Resolve(url, camera), true, true, true, 3000, 3000, Demux.none);
            }
            else
            {
                permissionMonitor = new PermissionMonitor(
                    () =>
                    {
                        permissionSetter.SetGroups(permissionManager.CurrentUser);
                        return permissionManager.HasCameraPermission(camera, vlcWindow);
                    },
                    () =>
                    {
                        Initialize();
                        vlcWindow.Start(CameraUrl.Resolve(url, camera), true, true, true, 3000, 3000, Demux.none);
                    }
                );
                permissionMonitor.Start();
            }
        }

        private void Initialize()
        {
            var userId = permissionManager.CurrentUser?.Tag.Id ?? 0;
            var text = personalOptionsRepository.GetOsdText(userId, CameraUrl.GetDisplayText(url, camera), camera, gridCamera);
            var osdSettings = personalOptionsRepository.GetOsdSettings(userId);
            OsdSetter.SetInfo(this, vlcWindow, gridCamera, osdSettings, text, newText => vlcWindow.MediaPlayer?.SetMarqueeString(LibVLCSharp.Shared.VideoMarqueeOption.Text, newText));
        }

        private void OnExit()
        {
            if (Interlocked.Exchange(ref onExit, 1) == 0)
            {
                kBD300ASimulatorServer?.Stop();
                fullScreenCameraMessageHandler?.Exit();
                try
                {
                    vlcWindow.Stop();
                }
                catch (Exception ex)
                {
                    DebugErrorBox.Show(ex);
                }
            }
        }

        private void VlcCameraWindow_FormClosing(object sender, FormClosingEventArgs e)
        {
            this.HideWhileClosing();
            OnExit();
        }

        private void CloseToolStripMenuItem_Click(object sender, EventArgs e)
        {
            this.Exit();
        }
    }
}
