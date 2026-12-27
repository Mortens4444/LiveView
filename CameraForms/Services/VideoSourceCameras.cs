using Database.Interfaces;
using Database.Models;
using LiveView.Core.Services;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CameraForms.Services
{
    /// <summary>
    /// The permission to view a video source of an agent. A full screen window gets only the address of the agent and the name of the video source,
    /// but the permission belongs to the cameras that show it.
    /// </summary>
    public static class VideoSourceCameras
    {
        /// <summary>The cameras that show the video source: their stream URL is "address of the agent|name of the video source", or they refer to it by its id.</summary>
        public static List<Camera> Select(ICameraRepository cameraRepository, IVideoSourceRepository videoSourceRepository, string serverIp, string videoSourceName)
        {
            if (cameraRepository == null)
            {
                throw new ArgumentNullException(nameof(cameraRepository));
            }

            var streamUrl = $"{serverIp}|{videoSourceName}";
            var videoSourceId = videoSourceRepository?.SelectVideoSourceAndAgentInfoByName(serverIp, videoSourceName)?.Item2?.Id;
            return cameraRepository.SelectAll()
                .Where(camera => String.Equals(camera.StreamUrl, streamUrl, StringComparison.OrdinalIgnoreCase)
                    || (videoSourceId.HasValue && camera.VideoSourceId == videoSourceId))
                .ToList();
        }

        /// <summary>
        /// A logged in user may view the video source with the permission of any of its cameras. A video source of an agent that no camera shows has
        /// no permission that could be given: only the users who may create or modify cameras may view it, because they can give themselves a camera
        /// for it. The others have to wait until it is added as a camera. When the camera of a grid cell is not found, nothing is shown.
        /// </summary>
        public static bool MayView(PermissionManager<User> permissionManager, IReadOnlyCollection<Camera> cameras, GridCamera gridCamera)
        {
            if (permissionManager?.CurrentUser == null || cameras == null)
            {
                return false;
            }

            return cameras.Count == 0
                ? gridCamera?.CameraId == null && MayManageCameras(permissionManager)
                : cameras.Any(camera => CameraPermissionChecker.MayView(permissionManager.CurrentUser, camera));
        }

        private static bool MayManageCameras(PermissionManager<User> permissionManager)
        {
            return permissionManager.HasPermission(CameraManagementPermissions.Create) == AccessResult.Allowed
                || permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed;
        }
    }
}
