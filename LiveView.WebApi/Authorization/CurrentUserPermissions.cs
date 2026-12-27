using Database.Interfaces;
using LiveView.Core.Services;
using Mtf.Permissions.Models;
using System.Security.Claims;

namespace LiveView.WebApi.Authorization
{
    /// <summary>
    /// Builds the permission set of the authenticated caller the same way the desktop app builds it (via PermissionSetter),
    /// from the database at every request: a revoked permission counts from the next request, not from the next login.
    /// </summary>
    public class CurrentUserPermissions
    {
        private readonly IUserRepository userRepository;
        private readonly PermissionSetter permissionSetter;

        public CurrentUserPermissions(IUserRepository userRepository, PermissionSetter permissionSetter)
        {
            this.userRepository = userRepository;
            this.permissionSetter = permissionSetter;
        }

        /// <summary>The user of the token with its groups; null when the token has no valid user (e.g. it was deleted since the login).</summary>
        public User<Database.Models.User>? Get(ClaimsPrincipal principal)
        {
            if (!int.TryParse(principal.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId))
            {
                return null;
            }

            var dbUser = userRepository.Select(userId);
            if (dbUser == null || !dbUser.Active)
            {
                return null;
            }

            var permissionUser = new User<Database.Models.User>
            {
                Id = dbUser.Id,
                Username = dbUser.Username,
                Tag = dbUser
            };
            permissionSetter.SetGroups(permissionUser);
            return permissionUser;
        }
    }
}
