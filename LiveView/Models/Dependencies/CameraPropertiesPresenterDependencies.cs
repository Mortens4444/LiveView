using Database.Interfaces;
using LiveView.Core.Services.MotionRecording;
using LiveView.Core.Services;
using LiveView.Forms;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;

namespace LiveView.Models.Dependencies
{
    public class CameraPropertiesPresenterDependencies : BasePresenterDependencies
    {
        public CameraPropertiesPresenterDependencies(
            FormFactory formFactory,
            PermissionManager<Database.Models.User> permissionManager,
            ICameraFunctionRepository cameraFunctionRepository,
            IGeneralOptionsRepository generalOptionsRepository,
            ICameraRepository cameraRepository,
            IAgentRepository agentRepository,
            IVideoSourceRepository videoSourceRepository,
            MotionRecordingService motionRecordingService,
            ILogger<CameraProperties> logger)
            : base(generalOptionsRepository, formFactory)
        {
            PermissionManager = permissionManager;
            AgentRepository = agentRepository;
            VideoSourceRepository = videoSourceRepository;
            CameraRepository = cameraRepository;
            CameraFunctionRepository = cameraFunctionRepository;
            MotionRecordingService = motionRecordingService;
            Logger = logger;
        }

        public PermissionManager<Database.Models.User> PermissionManager { get; private set; }

        public ICameraRepository CameraRepository { get; private set; }

        public ICameraFunctionRepository CameraFunctionRepository { get; private set; }

        public ILogger<CameraProperties> Logger { get; private set; }

        public IAgentRepository AgentRepository { get; private set; }

        public IVideoSourceRepository VideoSourceRepository { get; private set; }

        public MotionRecordingService MotionRecordingService { get; private set; }
    }
}
