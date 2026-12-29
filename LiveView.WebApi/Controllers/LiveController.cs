using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services;
using LiveView.Core.Services;
using LiveView.Recording;
using LiveView.WebApi.Authorization;
using LiveView.WebApi.Dto;
using LiveView.WebApi.Services;
using Microsoft.AspNetCore.Mvc;
using Mtf.Permissions.Enums;

namespace LiveView.WebApi.Controllers
{
    /// <summary>
    /// The API of the phone page (wwwroot/mobile): the cameras of the caller, their live picture and their PTZ commands.
    /// Everything is limited by the same permissions as in the desktop app: the camera permissions of the user's groups
    /// (a camera without permission is answered as a missing one) and the pan, tilt, zoom and preset permissions.
    /// </summary>
    [ApiController]
    [Route("api/live/cameras")]
    public class LiveController : ControllerBase
    {
        private readonly ILogger<LiveController> logger;
        private readonly ICameraRepository cameraRepository;
        private readonly ICameraFunctionRepository cameraFunctionRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly CurrentUserPermissions currentUserPermissions;
        private readonly LiveCameraStream liveCameraStream;

        public LiveController(
            ILogger<LiveController> logger,
            ICameraRepository cameraRepository,
            ICameraFunctionRepository cameraFunctionRepository,
            IVideoSourceRepository videoSourceRepository,
            CurrentUserPermissions currentUserPermissions,
            LiveCameraStream liveCameraStream)
        {
            this.logger = logger;
            this.cameraRepository = cameraRepository;
            this.cameraFunctionRepository = cameraFunctionRepository;
            this.videoSourceRepository = videoSourceRepository;
            this.currentUserPermissions = currentUserPermissions;
            this.liveCameraStream = liveCameraStream;
        }

        [HttpGet]
        public ActionResult<IEnumerable<LiveCameraDto>> GetCameras()
        {
            var user = currentUserPermissions.Get(User);
            if (user == null)
            {
                return Unauthorized();
            }

            var functions = cameraFunctionRepository.SelectAll().ToLookup(function => function.CameraId);
            return Ok(cameraRepository.SelectAll()
                .Where(camera => CameraPermissionChecker.MayView(user, camera))
                .Select(camera => new LiveCameraDto
                {
                    Id = camera.Id,
                    Name = camera.CameraName,
                    Server = camera.ServerDisplayName,
                    CanView = LiveCameraStream.CanView(camera, AgentVideoSource.Find(camera, videoSourceRepository)),
                    Functions = functions[camera.Id].Select(function => function.FunctionId).Distinct()
                        .Where(function => MayUse(user, function)).Order().Select(function => function.ToString()).ToList()
                })
                .OrderBy(camera => camera.Server, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(camera => camera.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList());
        }

        /// <summary>The live picture: multipart/x-mixed-replace, every part (JPEG, or WebP or PNG from an agent) has a Content-Type and a Content-Length.</summary>
        [HttpGet("{id}/stream")]
        public async Task<IActionResult> GetStream(int id, CancellationToken cancellationToken)
        {
            var user = currentUserPermissions.Get(User);
            if (user == null)
            {
                return Unauthorized();
            }

            var camera = cameraRepository.Select(id);
            if (camera == null || !CameraPermissionChecker.MayView(user, camera))
            {
                return NotFound();
            }

            var videoSource = AgentVideoSource.Find(camera, videoSourceRepository);
            if (!LiveCameraStream.CanView(camera, videoSource))
            {
                return Problem("The camera has no MJPEG stream.", statusCode: StatusCodes.Status415UnsupportedMediaType);
            }

            try
            {
                using var connection = await liveCameraStream.OpenAsync(camera, videoSource, cancellationToken).ConfigureAwait(false);
                Response.ContentType = LiveCameraStream.ContentType;
                Response.Headers.CacheControl = "no-store";
                await connection.CopyToAsync(Response.Body, cancellationToken).ConfigureAwait(false);
                return new EmptyResult();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The phone closed the camera.
                return new EmptyResult();
            }
            catch (Exception ex) when (!Response.HasStarted && (ex is HttpRequestException || ex is IOException || ex is InvalidDataException))
            {
                logger.LogWarning("The stream of camera {CameraId} cannot be opened: {Reason}", id, ex.Message);
                return Problem("The camera does not send a picture.", statusCode: StatusCodes.Status502BadGateway);
            }
        }

        /// <summary>Sends a PTZ command (a custom command of the camera, e.g. PTZ_Left, PTZ_Stop or PTZ_Load_Preset_1) and waits for the answer of the camera.</summary>
        [HttpPost("{id}/functions/{function}")]
        public async Task<IActionResult> SendFunction(int id, CameraFunctionType function)
        {
            var user = currentUserPermissions.Get(User);
            if (user == null)
            {
                return Unauthorized();
            }

            var camera = cameraRepository.Select(id);
            if (camera == null || !CameraPermissionChecker.MayView(user, camera))
            {
                return NotFound();
            }

            if (!MayUse(user, function))
            {
                return Forbid();
            }

            var cameraFunction = cameraFunctionRepository.SelectWhere(new { CameraId = id }).FirstOrDefault(item => item.FunctionId == function);
            if (cameraFunction == null)
            {
                return NotFound();
            }

            var error = await CameraCommandSender.SendAsync(CameraUrl.Resolve(cameraFunction.FunctionCallback, camera)).ConfigureAwait(false);
            if (error == null)
            {
                return NoContent();
            }

            logger.LogWarning("Command {Function} of camera {CameraId} failed: {Reason}", function, id, error);
            return Problem("The camera did not accept the command.", statusCode: StatusCodes.Status502BadGateway);
        }

        /// <summary>The same permissions as on the control center. Only PTZ functions: the others (reboot, factory reset...) are never sent from here.</summary>
        private static bool MayUse(Mtf.Permissions.Models.User<User> user, CameraFunctionType function)
        {
            bool Has(CameraManagementPermissions permission) => user.HasPermission(permission) == AccessResult.Allowed;

            switch (function)
            {
                case CameraFunctionType.PTZ_Up:
                case CameraFunctionType.PTZ_Down:
                    return Has(CameraManagementPermissions.Tilt);
                case CameraFunctionType.PTZ_Left:
                case CameraFunctionType.PTZ_Right:
                    return Has(CameraManagementPermissions.Pan);
                case CameraFunctionType.PTZ_Up_And_Left:
                case CameraFunctionType.PTZ_Up_And_Right:
                case CameraFunctionType.PTZ_Down_And_Left:
                case CameraFunctionType.PTZ_Down_And_Right:
                    return Has(CameraManagementPermissions.PanTilt);
                case CameraFunctionType.PTZ_Zoom_In:
                    return Has(CameraManagementPermissions.ZoomIn);
                case CameraFunctionType.PTZ_Zoom_Out:
                    return Has(CameraManagementPermissions.ZoomOut);
                case CameraFunctionType.PTZ_Stop:
                    // Whoever may start any of the moves may stop it.
                    return Has(CameraManagementPermissions.Tilt) || Has(CameraManagementPermissions.Pan)
                        || Has(CameraManagementPermissions.ZoomIn) || Has(CameraManagementPermissions.ZoomOut);
                case CameraFunctionType.PTZ_Go_To_Home:
                    return Has(CameraManagementPermissions.Preset);
                default:
                    return function >= CameraFunctionType.PTZ_Load_Preset_0 && function <= CameraFunctionType.PTZ_Load_Preset_20
                        && Has(CameraManagementPermissions.Preset);
            }
        }
    }
}
