using CameraForms.Services;
using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.Services;
using LiveView.Core.Services.MotionRecording;
using LiveView.Core.Services.Net;
using LiveView.Models.Dependencies;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using Mtf.Permissions.Services;
using System;

namespace LiveView.Services
{
    /// <summary>Opens the live picture of the camera that an object of a map refers to.</summary>
    public class MapObjectPictures
    {
        private readonly ICameraRepository cameraRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly IAgentRepository agentRepository;
        private readonly PermissionManager<User> permissionManager;
        private readonly ILogger<MapObjectPictures> logger;

        public MapObjectPictures(MapObjectPicturesDependencies dependencies)
        {
            cameraRepository = dependencies.CameraRepository;
            videoSourceRepository = dependencies.VideoSourceRepository;
            agentRepository = dependencies.AgentRepository;
            permissionManager = dependencies.PermissionManager;
            logger = dependencies.Logger;
        }

        /// <summary>Only the picture of a camera can be shown: of the one the object opens, moves to a preset, or of the video source it opens.</summary>
        public static bool HasCamera(MapActionType actionType)
        {
            return actionType == MapActionType.OpenCamera || actionType == MapActionType.GoToPreset || actionType == MapActionType.OpenVideoSource;
        }

        /// <summary>
        /// Null when the object has no camera, nobody is logged in, or the picture of its mode cannot be shown here (video server, Sunell):
        /// then the object is shown with its own image. When the user must not view the camera, a picture that tells this.
        /// </summary>
        public virtual CameraPictureSource Open(MapActionType actionType, int referencedId)
        {
            switch (actionType)
            {
                case MapActionType.OpenCamera:
                case MapActionType.GoToPreset:
                    return Open(cameraRepository.Select(referencedId));
                case MapActionType.OpenVideoSource:
                    var videoSource = videoSourceRepository.Select(referencedId);
                    return videoSource == null ? null : Open(agentRepository.Select(videoSource.AgentId), videoSource);
                default:
                    return null;
            }
        }

        private CameraPictureSource Open(Camera camera)
        {
            if (camera == null)
            {
                return null;
            }

            if (!CameraPermissionChecker.MayView(permissionManager?.CurrentUser, camera))
            {
                return OpenNoPermission();
            }

            switch (camera.FullscreenMode)
            {
                case CameraMode.VideoSource:
                    var info = camera.VideoSourceId.HasValue ? videoSourceRepository.SelectVideoSourceInfo(camera.VideoSourceId) : camera.StreamUrl?.GetVideoSourceInfo();
                    var stored = info == null ? null : videoSourceRepository.SelectVideoSourceAndAgentInfoByName(info.Item1, info.Item2);
                    return stored?.Item1 == null || stored.Item2 == null ? null : OpenVideoSource(info.Item1, info.Item2);
                case CameraMode.AxVideoPlayer:
                case CameraMode.SunellCamera:
                case CameraMode.SunellLegacyCamera:
                    return null;
                default:
                    return String.IsNullOrWhiteSpace(camera.StreamUrl) ? null : CameraPictureSource.Open(camera, RecorderLocator.Default.GetStreamSource, logger);
            }
        }

        private CameraPictureSource Open(Database.Models.Agent agent, VideoSource videoSource)
        {
            if (agent == null)
            {
                return null;
            }

            var cameras = VideoSourceCameras.Select(cameraRepository, videoSourceRepository, agent.ServerIp, videoSource.Name);
            return VideoSourceCameras.MayView(permissionManager, cameras, null) ? OpenVideoSource(agent.ServerIp, videoSource.Name) : OpenNoPermission();
        }

        private CameraPictureSource OpenNoPermission()
        {
            return permissionManager?.CurrentUser == null
                ? null
                : CameraPictureSource.FromPicture(NoPermissionPicture.Create(), "You have no permission to view this camera, see User and group management.");
        }

        private CameraPictureSource OpenVideoSource(string serverIp, string name)
        {
            return CameraPictureSource.Open(serverIp, name, () => videoSourceRepository.SelectVideoSourceAndAgentInfoByName(serverIp, name)?.Item2?.Port, CameraStreamPassword.Get, logger);
        }
    }
}
