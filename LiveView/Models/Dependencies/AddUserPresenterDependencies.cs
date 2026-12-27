using Database.Interfaces;
using Database.Models;
using LiveView.Forms;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;

namespace LiveView.Models.Dependencies
{
    public class AddUserPresenterDependencies : BasePresenterDependencies
    {
        public AddUserPresenterDependencies(
            IGeneralOptionsRepository generalOptionsRepository,
            PermissionManager<User> permissionManager,
            IUserRepository userRepository,
            IGroupMembersRepository groupMembersRepository,
            ILogger<AddUser> logger)
            : base(generalOptionsRepository)
        {
            PermissionManager = permissionManager;
            UserRepository = userRepository;
            GroupMembersRepository = groupMembersRepository;
            Logger = logger;
        }

        public PermissionManager<User> PermissionManager { get; private set; }

        public IUserRepository UserRepository { get; private set; }

        public ILogger<AddUser> Logger { get; private set; }

        public IGroupMembersRepository GroupMembersRepository { get; private set; }
    }
}
