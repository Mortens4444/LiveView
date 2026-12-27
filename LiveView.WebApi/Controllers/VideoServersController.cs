using Database.Interfaces;
using Database.Models;
using LiveView.WebApi.Authorization;
using LiveView.WebApi.Dto;
using Microsoft.AspNetCore.Mvc;
using Mtf.Permissions.Enums;
using Mtf.Web.Interfaces;
using LiveView.WebApi.WebAPI;

namespace LiveView.WebApi.Controllers
{
    /// <summary>
    /// Controller for managing Server entities via REST API endpoints.
    /// Provides standard CRUD (Create, Read, Update, Delete) operations for VideoServer data.
    /// Sets the base route for this controller (e.g., /api/videoservers)
    /// </summary>
    [RequiresPermissionGroup(typeof(ServerManagementPermissions))]
    public class VideoServersController : ApiControllerBaseWithIntModelId<VideoServerDto, VideoServer, IVideoServerRepository, IConverter<VideoServer, VideoServerDto>>
    {
        private readonly ICameraRepository cameraRepository;

        public VideoServersController(
            ILogger<VideoServersController> logger,
            IVideoServerRepository repository,
            IConverter<VideoServer, VideoServerDto> converter,
            ICameraRepository cameraRepository)
            : base(logger, repository, converter)
        {
            this.cameraRepository = cameraRepository;
        }

        /// <summary>The cameras of the video server are deleted with it.</summary>
        [HttpDelete("{id}")]
        public override IActionResult Delete(int id)
        {
            var cameraIds = cameraRepository.SelectWhere(new { VideoServerId = id }).Select(camera => camera.Id).ToList();
            return cameraIds.Count > 0 && cameraRepository.SelectCamerasWithSavedData(cameraIds).Count > 0
                ? Conflict("The video server cannot be deleted, because saved images or read license plates belong to its cameras.")
                : base.Delete(id);
        }
    }
}
