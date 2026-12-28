using Database.Interfaces;
using Database.Models;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;

namespace LiveView.Models.Dependencies
{
    public class MapObjectPicturesDependencies
    {
        public MapObjectPicturesDependencies(
            ICameraRepository cameraRepository,
            IVideoSourceRepository videoSourceRepository,
            IAgentRepository agentRepository,
            PermissionManager<User> permissionManager,
            ILogger<MapObjectPictures> logger)
        {
            CameraRepository = cameraRepository;
            VideoSourceRepository = videoSourceRepository;
            AgentRepository = agentRepository;
            PermissionManager = permissionManager;
            Logger = logger;
        }

        public ICameraRepository CameraRepository { get; private set; }

        public IVideoSourceRepository VideoSourceRepository { get; private set; }

        public IAgentRepository AgentRepository { get; private set; }

        public PermissionManager<User> PermissionManager { get; private set; }

        public ILogger<MapObjectPictures> Logger { get; private set; }
    }
}
