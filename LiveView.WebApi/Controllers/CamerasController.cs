using Database.Interfaces;
using Database.Models;
using LiveView.Core.Services;
using LiveView.WebApi.Authorization;
using LiveView.WebApi.Converters;
using LiveView.WebApi.Dto;
using Microsoft.AspNetCore.Mvc;
using Mtf.Permissions.Enums;
using LiveView.WebApi.WebAPI;

namespace LiveView.WebApi.Controllers
{
    /// <summary>
    /// Controller for managing Camera entities via REST API endpoints.
    /// Provides standard CRUD (Create, Read, Update, Delete) operations for Camera data.
    /// Sets the base route for this controller (e.g., /api/cameras)
    /// </summary>
    [RequiresPermissionGroup(typeof(CameraManagementPermissions))]
    public class CamerasController : ApiControllerBaseWithIntModelId<CameraDto, Camera, ICameraRepository, CameraConverter>
    {
        private readonly CurrentUserPermissions currentUserPermissions;
        private Mtf.Permissions.Models.User<User>? user;

        public CamerasController(
            ILogger<CamerasController> logger,
            ICameraRepository repository,
            CameraConverter converter,
            CurrentUserPermissions currentUserPermissions)
            : base(logger, repository, converter)
        {
            this.currentUserPermissions = currentUserPermissions;
        }

        /// <summary>
        /// Who may modify the cameras sees all of them, as in the desktop app; the others only the ones they may view, and without the stream URL:
        /// it may hold the username and the password of the camera.
        /// </summary>
        private bool MayManage => (user ??= currentUserPermissions.Get(User))?.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed;

        [HttpDelete("{id}")]
        public override IActionResult Delete(int id)
        {
            var camera = Select(id);
            return camera != null && MaySee(camera) && Repository.SelectCamerasWithSavedData(new[] { id }).Count > 0
                ? Conflict("The camera cannot be deleted, because saved images or read license plates belong to it.")
                : base.Delete(id);
        }

        protected override bool MaySee(Camera model) => MayManage || CameraPermissionChecker.MayView(user, model);

        protected override CameraDto ToDto(Camera model)
        {
            var dto = base.ToDto(model);
            if (!MayManage)
            {
                dto.StreamUrl = null;
            }
            return dto;
        }
    }
}
