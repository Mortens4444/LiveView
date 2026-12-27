using Database.Interfaces;
using LiveView.Forms;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;

namespace LiveView.Models.Dependencies
{
    public class AddGroupPresenterDependencies : BasePresenterDependencies
    {
        public AddGroupPresenterDependencies(
            IGeneralOptionsRepository generalOptionsRepository,
            IGroupRepository groupRepository,
            IUserEventRepository userEventRepository,
            IOperationRepository operationRepository,
            ICameraRepository cameraRepository,
            IPermissionRepository permissionRepository,
            ICameraPermissionRepository cameraPermissionRepository,
            PermissionManager<Database.Models.User> permissionManager,
            ILogger<AddGroup> logger)
            : base(generalOptionsRepository)
        {
            GroupRepository = groupRepository;
            UserEventRepository = userEventRepository;
            OperationRepository = operationRepository;
            CameraRepository = cameraRepository;
            PermissionRepository = permissionRepository;
            CameraPermissionRepository = cameraPermissionRepository;
            PermissionManager = permissionManager;
            Logger = logger;
        }

        public IGroupRepository GroupRepository { get; private set; }

        public IUserEventRepository UserEventRepository { get; private set; }

        public IOperationRepository OperationRepository { get; private set; }

        public IPermissionRepository PermissionRepository { get; private set; }

        public PermissionManager<Database.Models.User> PermissionManager { get; private set; }

        public ILogger<AddGroup> Logger { get; private set; }

        public ICameraRepository CameraRepository { get; private set; }

        public ICameraPermissionRepository CameraPermissionRepository { get; private set; }
    }
}
