using CameraForms.Dto;
using CameraForms.Forms;
using CameraForms.Interfaces;
using Database.Interfaces;
using Database.Models;
using Database.Services;
using LiveView.Core.Dto;
using LiveView.Core.Enums.Display;
using LiveView.Core.Extensions;
using LiveView.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;
using Sequence.Dto;
using Sequence.Forms;
using System;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace Sequence.Services
{
    public class CameraWindowBuilder
    {
        private readonly ILogger<GridSequenceManager> logger;
        private readonly PermissionManager<User> permissionManager;
        private readonly IAgentRepository agentRepository;
        private readonly IPersonalOptionsRepository personalOptionsRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly ICameraPermissionRepository cameraPermissionRepository;
        private readonly IPermissionRepository permissionRepository;
        private readonly ICameraRepository cameraRepository;
        private readonly IGroupMembersRepository groupMembersRepository;
        private readonly IOperationRepository operationRepository;
        private readonly ICameraFunctionRepository cameraFunctionRepository;
        private readonly IGeneralOptionsRepository generalOptionsRepository;
        private readonly ICameraRegister cameraRegister;

        public CameraWindowBuilder(PermissionManager<User> permissionManager, ILogger<GridSequenceManager> logger,
            IAgentRepository agentRepository, ICameraRepository cameraRepository,
            ICameraPermissionRepository cameraPermissionRepository, IPermissionRepository permissionRepository, IOperationRepository operationRepository,
            ICameraFunctionRepository cameraFunctionRepository, IPersonalOptionsRepository personalOptionsRepository,
            IGroupMembersRepository groupMembersRepository, IVideoSourceRepository videoSourceRepository,
            IGeneralOptionsRepository generalOptionsRepository, ICameraRegister cameraRegister)
        {
            this.permissionManager = permissionManager;
            this.logger = logger;
            this.agentRepository = agentRepository;
            this.cameraRepository = cameraRepository;
            this.cameraFunctionRepository = cameraFunctionRepository;
            this.personalOptionsRepository = personalOptionsRepository;
            this.videoSourceRepository = videoSourceRepository;
            this.generalOptionsRepository = generalOptionsRepository;
            this.cameraPermissionRepository = cameraPermissionRepository;
            this.permissionRepository = permissionRepository;
            this.operationRepository = operationRepository;
            this.groupMembersRepository = groupMembersRepository;
            this.cameraRegister = cameraRegister;
        }

        public Form ShowVideoWindow(DisplayDto display, Form parentForm, CameraInfo camera, (Grid grid, SequenceGrid gridInSequence) gridInSequence, CancellationTokenSource cancellationTokenSource)
        {
            Form result = null;
            
            try
            {
                var hostedMode = GetHostedMode(camera);
                if (hostedMode.HasValue)
                {
                    result = StartHostedCameraWindow(display, camera, gridInSequence.grid, hostedMode.Value);
                }
                else if (camera is AxVideoPictureCameraInfo videoPictureCameraInfo)
                {
                    var rectangle = GridCameraLayoutService.Get(display, gridInSequence.grid, camera.GridCamera, LocationType.Window);
                    result = new AxVideoCameraWindow(permissionManager, cameraRepository, cameraPermissionRepository, permissionRepository, operationRepository,
                        groupMembersRepository, personalOptionsRepository, generalOptionsRepository, videoPictureCameraInfo.Camera, videoPictureCameraInfo.Server, rectangle, camera.GridCamera, cameraRegister)
                    {
                        MdiParent = parentForm
                    };
                }
                else if (camera is VideoCaptureSourceCameraInfo videoCaptureSourceCameraInfo)
                {
                    var rectangle = GridCameraLayoutService.Get(display, gridInSequence.grid, camera.GridCamera, LocationType.Window);
                    result = new VideoSourceCameraWindow(permissionManager, agentRepository, cameraPermissionRepository, permissionRepository, operationRepository,
                        groupMembersRepository, videoSourceRepository, cameraRepository, cameraFunctionRepository, personalOptionsRepository, videoCaptureSourceCameraInfo, rectangle, camera.GridCamera)
                    {
                        MdiParent = parentForm
                    };
                }
                else if (camera is FFMpegCameraInfo fFMpegCameraInfo)
                {
                    var rectangle = GridCameraLayoutService.Get(display, gridInSequence.grid, camera.GridCamera, LocationType.Window);
                    result = new FFMpegCameraWindow(permissionManager, cameraRepository, cameraPermissionRepository, permissionRepository, operationRepository,
                        groupMembersRepository, cameraFunctionRepository, personalOptionsRepository, fFMpegCameraInfo.Url, rectangle, camera.GridCamera)
                    {
                        MdiParent = parentForm
                    };
                }
                else if (camera is MortoGraphyCameraInfo mortoGraphyCameraInfo)
                {
                    var rectangle = GridCameraLayoutService.Get(display, gridInSequence.grid, camera.GridCamera, LocationType.Window);
                    result = new MortoGraphyCameraWindow(permissionManager, cameraRepository, cameraFunctionRepository, cameraPermissionRepository, permissionRepository, operationRepository,
                        groupMembersRepository, personalOptionsRepository, videoSourceRepository, mortoGraphyCameraInfo.Url, rectangle, camera.GridCamera)
                    {
                        MdiParent = parentForm
                    };
                }
                else if (camera is VlcCameraInfo vlcCameraInfo)
                {
                    var rectangle = GridCameraLayoutService.Get(display, gridInSequence.grid, camera.GridCamera, LocationType.Window);
                    result = new VlcCameraWindow(permissionManager, cameraRepository, cameraPermissionRepository, permissionRepository, operationRepository,
                        groupMembersRepository, cameraFunctionRepository, personalOptionsRepository, vlcCameraInfo.Url, rectangle, camera.GridCamera)
                    {
                        MdiParent = parentForm
                    };
                }
                else if (camera is OpenCvSharpCameraInfo openCvSharpCameraInfo)
                {
                    var rectangle = GridCameraLayoutService.Get(display, gridInSequence.grid, camera.GridCamera, LocationType.Window);
                    result = new OpenCvSharpCameraWindow(permissionManager, cameraRepository, cameraPermissionRepository, permissionRepository, operationRepository,
                        groupMembersRepository, cameraFunctionRepository, personalOptionsRepository, openCvSharpCameraInfo.Url, rectangle, camera.GridCamera)
                    {
                        MdiParent = parentForm
                    };
                }
                else if (camera is OpenCvSharp4CameraInfo openCvSharp4CameraInfo)
                {
                    var rectangle = GridCameraLayoutService.Get(display, gridInSequence.grid, camera.GridCamera, LocationType.Window);
                    result = new OpenCvSharp4CameraWindow(permissionManager, cameraRepository, cameraPermissionRepository, permissionRepository, operationRepository,
                        groupMembersRepository, cameraFunctionRepository, personalOptionsRepository, openCvSharp4CameraInfo.Url, rectangle, camera.GridCamera)
                    {
                        MdiParent = parentForm
                    };
                }
                else if (camera is SunellCameraInfo sunellCameraInfo)
                {
                    var rectangle = GridCameraLayoutService.Get(display, gridInSequence.grid, camera.GridCamera, LocationType.Screen);
                    result = new SunellCameraWindow(permissionManager, cameraRepository, cameraPermissionRepository, permissionRepository, operationRepository,
                        groupMembersRepository, personalOptionsRepository, sunellCameraInfo, rectangle, camera.GridCamera)
                    {
                        TopMost = AppConfig.GetBoolean(Database.Constants.TopMost)
                    };
                }
                else if (camera is SunellLegacyCameraInfo sunellLegacyCameraInfo)
                {
                    var rectangle = GridCameraLayoutService.Get(display, gridInSequence.grid, camera.GridCamera, LocationType.Screen);
                    result = new SunellLegacyCameraWindow(permissionManager, cameraRepository, cameraPermissionRepository, permissionRepository, operationRepository,
                        groupMembersRepository, personalOptionsRepository, sunellLegacyCameraInfo, rectangle, camera.GridCamera)
                    {
                        TopMost = AppConfig.GetBoolean(Database.Constants.TopMost)
                    };
                }

                if (result != null)
                {
                    result.Show();
                }
            }
            catch (Exception ex)
            {
                logger.LogException(ex, "Cannot open video window.");
            }

            return result;
        }

        /// <summary>The mode of a camera this (64-bit) process cannot show itself, see <see cref="X86CameraHost"/>; null for the others.</summary>
        private static Database.Enums.CameraMode? GetHostedMode(CameraInfo camera)
        {
            Database.Enums.CameraMode mode;
            switch (camera)
            {
                case AxVideoPictureCameraInfo _:
                    mode = Database.Enums.CameraMode.AxVideoPlayer;
                    break;
                case SunellCameraInfo _:
                    mode = Database.Enums.CameraMode.SunellCamera;
                    break;
                case SunellLegacyCameraInfo _:
                    mode = Database.Enums.CameraMode.SunellLegacyCamera;
                    break;
                default:
                    return null;
            }

            return X86CameraHost.IsNeeded(mode) ? mode : (Database.Enums.CameraMode?)null;
        }

        /// <summary>
        /// The 32-bit copy of CameraApp shows the camera in the rectangle of its grid cell (on the screen, above the Sequence window);
        /// the returned window stands for it in the grid.
        /// </summary>
        private Form StartHostedCameraWindow(DisplayDto display, CameraInfo camera, Grid grid, Database.Enums.CameraMode mode)
        {
            var rectangle = GridCameraLayoutService.Get(display, grid, camera.GridCamera, LocationType.Screen);
            var arguments = new[]
            {
                "0",
                (permissionManager.CurrentUser?.Tag.Id ?? 0).ToString(CultureInfo.InvariantCulture),
                (camera.GridCamera.CameraId ?? 0).ToString(CultureInfo.InvariantCulture),
                rectangle.Left.ToString(CultureInfo.InvariantCulture),
                rectangle.Top.ToString(CultureInfo.InvariantCulture),
                rectangle.Width.ToString(CultureInfo.InvariantCulture),
                rectangle.Height.ToString(CultureInfo.InvariantCulture),
                ((int)mode).ToString(CultureInfo.InvariantCulture)
            };
            logger.LogInformation($"Camera {camera.GridCamera.CameraId} ({mode}) is shown by {X86CameraHost.GetHostExe(mode)}: {String.Join(" ", arguments)}");
            return new HostedCameraWindow(X86CameraHost.Start(mode, arguments, ProcessUtils.GetProcessId()));
        }
    }
}
