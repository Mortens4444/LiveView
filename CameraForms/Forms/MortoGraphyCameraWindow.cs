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
using LiveView.Core.Services.MotionRecording;
using LiveView.Core.Services.Pipe;
using Microsoft.Extensions.DependencyInjection;
using Mtf.Permissions.Services;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace CameraForms.Forms
{
    public partial class MortoGraphyCameraWindow : Form
    {
        private readonly ICameraRepository cameraRepository;
        private readonly ICameraFunctionRepository cameraFunctionRepository;
        private readonly IPersonalOptionsRepository personalOptionsRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly KBD300ASimulatorServer kBD300ASimulatorServer;
        private readonly PermissionManager<User> permissionManager;
        private readonly PermissionSetter permissionSetter;
        private readonly GridCamera gridCamera;
        private readonly Camera camera;
        private readonly ICameraRegister cameraRegister;

        private PermissionMonitor permissionMonitor;
        private Rectangle rectangle;
        private string url;
        private FullScreenCameraMessageHandler fullScreenCameraMessageHandler;
        private int bufferSize;
        private int onExit;

        /// <summary>The stream comes from the recorder service, not from the camera.</summary>
        private bool viaRecorder;
        private DateTime lastRecorderCheck;

        public MortoGraphyCameraWindow(PermissionManager<User> permissionManager,
            ICameraRepository cameraRepository, ICameraFunctionRepository cameraFunctionRepository,
            ICameraPermissionRepository cameraPermissionRepository, IPermissionRepository permissionRepository,
            IOperationRepository operationRepository, IGroupMembersRepository groupMembersRepository,
            IPersonalOptionsRepository personalOptionsRepository, IVideoSourceRepository videoSourceRepository,
            string url, Rectangle rectangle, GridCamera gridCamera)
        {
            InitializeComponent();
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();

            this.url = url;
            this.rectangle = rectangle;
            this.cameraRepository = cameraRepository;
            this.cameraFunctionRepository = cameraFunctionRepository;
            this.videoSourceRepository = videoSourceRepository;
            this.permissionManager = permissionManager;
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
            SetBufferSize();
        }

        public MortoGraphyCameraWindow(CameraLaunchContext cameraLaunchContext)
        {
            if (cameraLaunchContext == null)
            {
                throw new ArgumentNullException(nameof(cameraLaunchContext));
            }

            InitializeComponent();
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            UpdateStyles();

            kBD300ASimulatorServer = new KBD300ASimulatorServer();
            
            cameraFunctionRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<ICameraFunctionRepository>();
            cameraRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<ICameraRepository>();
            videoSourceRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<IVideoSourceRepository>();
            personalOptionsRepository = cameraLaunchContext.ServiceProvider.GetRequiredService<IPersonalOptionsRepository>();
            cameraRegister = cameraLaunchContext.ServiceProvider.GetRequiredService<ICameraRegister>();

            var permission = cameraLaunchContext.CreatePermission(this);
            permissionManager = permission.Item1;
            permissionSetter = permission.Item2;
            gridCamera = cameraLaunchContext.GetOsd();

            var display = cameraLaunchContext.GetDisplay();
            rectangle = display?.Bounds ?? cameraLaunchContext.Rectangle;

            SetBufferSize();
            camera = cameraRepository.Select(cameraLaunchContext.CameraId);
            url = camera?.StreamUrl;
            if (url == null)
            {
                url = $"{cameraLaunchContext.ServerIp}|{cameraLaunchContext.VideoCaptureSource}";
            }
            
            SetupFullscreenPtz(cameraLaunchContext.UserId, cameraLaunchContext.CameraId, display);
        }

        /// <summary>
        /// A slow camera (or network) needs longer timeouts: when its images take several seconds to arrive,
        /// the default timeouts would reopen the stream (losing the half received image) and show "No signal".
        /// </summary>
        private void SetTimeouts()
        {
            var readTimeoutInSeconds = AppConfig.GetInt32(Database.Constants.MortoGraphyReadTimeoutInSeconds);
            if (readTimeoutInSeconds > 0)
            {
                mortoGraphyWindow.ReadTimeout = TimeSpan.FromSeconds(readTimeoutInSeconds);
            }

            var noSignalTimeoutInSeconds = AppConfig.GetInt32(Database.Constants.MortoGraphyNoSignalTimeoutInSeconds);
            if (noSignalTimeoutInSeconds > 0)
            {
                mortoGraphyWindow.NoSignalTimeout = TimeSpan.FromSeconds(noSignalTimeoutInSeconds);
            }
        }

        private void SetBufferSize()
        {
            bufferSize = AppConfig.GetInt32(Database.Constants.VideoCaptureClientBufferSize, 409600);
        }

        private void SetupFullscreenPtz(long userId, long cameraId, DisplayDto display)
        {
            // Without a display the camera is in a grid cell of a Sequence, see CameraLaunchContext.IsInRectangle.
            if (display != null)
            {
                fullScreenCameraMessageHandler = new FullScreenCameraMessageHandler(userId, cameraId, camera, this, display, CameraMode.MortoGraphy, cameraFunctionRepository, cameraRegister);
                kBD300ASimulatorServer.StartPipeServerAsync(Database.Constants.PipeServerName, cameraId, fullScreenCameraMessageHandler.ExecuteKbd300AMessage);
            }

            Console.CancelKeyPress += (sender, e) => OnExit();
            Application.ApplicationExit += (sender, e) => OnExit();
            AppDomain.CurrentDomain.ProcessExit += (sender, e) => OnExit();
        }

        private void MortoGraphyWindow_Load(object sender, EventArgs e)
        {
            this.SetFormRegion(rectangle);
        }

        private void MortoGraphyWindow_Shown(object sender, EventArgs e)
        {
            if (!permissionManager.HasCamera(camera))
            {
                return;
            }

            Initialize();
            if (fullScreenCameraMessageHandler != null)
            {
                OwnScreen.HideFromItsCamera(this, CameraUrl.GetDisplayText(camera.StreamUrl, camera), rectangle);
            }

            if (permissionManager.HasCameraPermission(camera, mortoGraphyWindow))
            {
                StartStream();
            }
            else
            {
                permissionMonitor = new PermissionMonitor(
                    () =>
                    {
                        permissionSetter.SetGroups(permissionManager.CurrentUser);
                        return permissionManager.HasCameraPermission(camera, mortoGraphyWindow);
                    },
                    () =>
                    {
                        Initialize();
                        StartStream();
                    }
                );
                permissionMonitor.Start();
            }
        }

        /// <summary>
        /// When the recorder service serves the camera (it is in its recorder.json), the camera is watched through it (the camera sends its stream
        /// only once, to the recorder); otherwise directly. Only the camera's own MJPEG stream goes through the recorder, not a video source or an agent endpoint.
        /// </summary>
        private void StartStream()
        {
            var source = camera != null && String.Equals(url, camera.StreamUrl, StringComparison.Ordinal)
                ? RecorderLocator.Default.GetStreamSource(camera)
                : null;
            viaRecorder = source != null;
            if (viaRecorder)
            {
                mortoGraphyWindow.ErrorOccurred -= MortoGraphyWindow_ErrorOccurred;
                mortoGraphyWindow.ErrorOccurred += MortoGraphyWindow_ErrorOccurred;
                mortoGraphyWindow.Username = source.Username;
                mortoGraphyWindow.Password = source.Password;
                mortoGraphyWindow.ServerCertificateHash = source.CertificateHash;
                mortoGraphyWindow.Start(source.Url);
            }
            else
            {
                mortoGraphyWindow.Start(CameraUrl.Resolve(url, camera));
            }
        }

        /// <summary>The recorder stopped or does not serve the camera any more: the window goes on with the camera itself.</summary>
        private void MortoGraphyWindow_ErrorOccurred(object sender, Mtf.Network.EventArg.ExceptionEventArgs e)
        {
            if (!viaRecorder || DateTime.UtcNow - lastRecorderCheck < TimeSpan.FromSeconds(10))
            {
                return;
            }

            lastRecorderCheck = DateTime.UtcNow;
            if (RecorderLocator.Default.GetStreamSource(camera) != null)
            {
                return;
            }

            viaRecorder = false;
            this.InvokeIfRequired(() =>
            {
                if (Interlocked.CompareExchange(ref onExit, 0, 0) != 0)
                {
                    return;
                }

                mortoGraphyWindow.Stop();
                mortoGraphyWindow.ServerCertificateHash = null;
                mortoGraphyWindow.Username = null;
                mortoGraphyWindow.Password = null;
                mortoGraphyWindow.Start(CameraUrl.Resolve(url, camera));
            });
        }

        private void Initialize()
        {
            var userId = permissionManager.CurrentUser?.Tag.Id ?? 0;
            mortoGraphyWindow.BufferSize = bufferSize;
            SetTimeouts();
            var text = personalOptionsRepository.GetOsdText(userId, CameraUrl.GetDisplayText(url, camera), camera, gridCamera);
            var osdSettings = personalOptionsRepository.GetOsdSettings(userId);
            OsdSetter.SetInfo(this, mortoGraphyWindow, gridCamera, osdSettings, text);

            if (url?.IndexOf('|') > 0)
            {
                var videoSourceNameInfo = url.Split('|');

                var videoSourceInfo = videoSourceRepository.SelectVideoSourceAndAgentInfoByName(videoSourceNameInfo[0], videoSourceNameInfo[1]);
                if (videoSourceInfo?.Item1 == null || videoSourceInfo.Item2 == null)
                {
                    throw new InvalidOperationException($"The video source '{videoSourceNameInfo[1]}' of the agent {videoSourceNameInfo[0]} does not exist any more.");
                }

                url = $"{videoSourceInfo.Item1.ServerIp}:{videoSourceInfo.Item2.Port}";
            }
        }

        private void OnExit()
        {
            if (Interlocked.Exchange(ref onExit, 1) == 0)
            {
                fullScreenCameraMessageHandler?.Exit();
                kBD300ASimulatorServer?.Stop();
                mortoGraphyWindow.Stop();
            }
        }

        private void MortoGraphyWindow_FormClosing(object sender, FormClosingEventArgs e)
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
