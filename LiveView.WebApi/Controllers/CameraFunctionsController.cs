using Database.Interfaces;
using Database.Models;
using LiveView.WebApi.Authorization;
using LiveView.WebApi.Dto;
using Mtf.Permissions.Enums;
using Mtf.Web.Interfaces;
using LiveView.WebApi.WebAPI;

namespace LiveView.WebApi.Controllers
{
    /// <summary>
    /// Controller for managing CameraFunction entities via REST API endpoints.
    /// </summary>
    [RequiresPermissionGroup(typeof(CameraManagementPermissions))]
    public class CameraFunctionsController : ApiControllerBaseWithIntModelId<CameraFunctionDto, CameraFunction, ICameraFunctionRepository, IConverter<CameraFunction, CameraFunctionDto>>
    {
        private readonly CurrentUserPermissions currentUserPermissions;
        private bool? mayManage;

        public CameraFunctionsController(
            ILogger<CameraFunctionsController> logger,
            ICameraFunctionRepository repository,
            IConverter<CameraFunction, CameraFunctionDto> converter,
            CurrentUserPermissions currentUserPermissions)
            : base(logger, repository, converter)
        {
            this.currentUserPermissions = currentUserPermissions;
        }

        /// <summary>The URL of the command may hold the username and the password of the camera: only who may modify the cameras gets it.</summary>
        protected override CameraFunctionDto ToDto(CameraFunction model)
        {
            var dto = base.ToDto(model);
            mayManage ??= currentUserPermissions.Get(User)?.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed;
            if (mayManage != true)
            {
                dto.FunctionCallback = null!;
            }
            return dto;
        }
    }
}