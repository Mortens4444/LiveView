using Database.Interfaces;
using LiveView.Forms;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;

namespace LiveView.Models.Dependencies
{
    public class MapCreatorPresenterDependencies : BasePresenterDependencies
    {
        public MapCreatorPresenterDependencies(
            IAgentRepository agentRepository,
            IVideoServerRepository videoServerRepository,
            ICameraRepository cameraRepository,
            ICameraFunctionRepository cameraFunctionRepository,
            IVideoSourceRepository videoSourceRepository,
            IGridCameraRepository gridCameraRepository,
            IGeneralOptionsRepository generalOptionsRepository,
            IMapRepository mapRepository,
            IActionObjectRepository actionObjectRepository,
            IMapActionObjectRepository mapActionObjectRepository,
            MapObjectPictures mapObjectPictures,
            PermissionManager<Database.Models.User> permissionManager,
            ILogger<MapCreator> logger)
            : base(generalOptionsRepository)
        {
            AgentRepository = agentRepository;
            CameraRepository = cameraRepository;
            CameraFunctionRepository = cameraFunctionRepository;
            GridCameraRepository = gridCameraRepository;
            VideoServerRepository = videoServerRepository;
            MapRepository = mapRepository;
            ActionObjectRepository = actionObjectRepository;
            MapActionObjectRepository = mapActionObjectRepository;
            VideoSourceRepository = videoSourceRepository;
            MapObjectPictures = mapObjectPictures;
            PermissionManager = permissionManager;
            Logger = logger;
        }

        public PermissionManager<Database.Models.User> PermissionManager { get; private set; }

        public MapObjectPictures MapObjectPictures { get; private set; }

        public IAgentRepository AgentRepository { get; private set; }

        public IVideoServerRepository VideoServerRepository { get; private set; }
        
        public ICameraRepository CameraRepository { get; private set; }

        public ICameraFunctionRepository CameraFunctionRepository { get; private set; }

        public IGridCameraRepository GridCameraRepository { get; private set; }

        public IMapRepository MapRepository { get; private set; }

        public IActionObjectRepository ActionObjectRepository { get; private set; }

        public IMapActionObjectRepository MapActionObjectRepository { get; private set; }

        public IVideoSourceRepository VideoSourceRepository { get; private set; }

        public ILogger<MapCreator> Logger { get; private set; }
    }
}
