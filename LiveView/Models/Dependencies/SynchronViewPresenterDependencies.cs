using Database.Interfaces;
using LiveView.Forms;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;

namespace LiveView.Models.Dependencies
{
    public class SynchronViewPresenterDependencies : BasePresenterDependencies
    {
        public SynchronViewPresenterDependencies(
            IGeneralOptionsRepository generalOptionsRepository,
            ICameraRepository cameraRepository,
            IVideoServerRepository videoServerRepository,
            PermissionManager<Database.Models.User> permissionManager,
            ILogger<SynchronView> logger)
            : base(generalOptionsRepository)
        {
            PermissionManager = permissionManager;
            CameraRepository = cameraRepository;
            VideoServerRepository = videoServerRepository;
            Logger = logger;
        }

        public ICameraRepository CameraRepository { get; private set; }
        
        public IVideoServerRepository VideoServerRepository { get; private set; }

        public PermissionManager<Database.Models.User> PermissionManager { get; private set; }

        public ILogger<SynchronView> Logger { get; private set; }
    }
}
