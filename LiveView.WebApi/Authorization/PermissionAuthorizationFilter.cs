using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Mtf.Permissions.Enums;
using System.Reflection;

namespace LiveView.WebApi.Authorization
{
    /// <summary>
    /// Enforces the Mtf.Permissions requirement declared via <see cref="RequiresPermissionGroupAttribute"/>
    /// on the executing controller, evaluated against the authenticated caller's own permission set
    /// (see <see cref="CurrentUserPermissions"/>) rather than any shared/static state.
    /// </summary>
    public class PermissionAuthorizationFilter : IAsyncActionFilter
    {
        private static readonly Dictionary<string, string[]> CandidatesByHttpMethod = new()
        {
            ["GET"] = new[] { "Select", "Read", "View" },
            ["POST"] = new[] { "Create" },
            ["PUT"] = new[] { "Update", "Edit" },
            ["PATCH"] = new[] { "Update", "Edit" },
            ["DELETE"] = new[] { "Delete" }
        };

        private readonly CurrentUserPermissions currentUserPermissions;

        public PermissionAuthorizationFilter(CurrentUserPermissions currentUserPermissions)
        {
            this.currentUserPermissions = currentUserPermissions;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var attribute = (context.ActionDescriptor as ControllerActionDescriptor)?
                .ControllerTypeInfo.GetCustomAttribute<RequiresPermissionGroupAttribute>();

            if (attribute == null)
            {
                await next().ConfigureAwait(false);
                return;
            }

            var permissionUser = currentUserPermissions.Get(context.HttpContext.User);
            if (permissionUser == null)
            {
                context.Result = new UnauthorizedResult();
                return;
            }

            var requiredPermission = ResolveRequiredPermission(attribute.PermissionGroup, context.HttpContext.Request.Method);
            if (permissionUser.HasPermission(requiredPermission) != AccessResult.Allowed)
            {
                context.Result = new ForbidResult();
                return;
            }

            await next().ConfigureAwait(false);
        }

        private static Enum ResolveRequiredPermission(Type permissionGroup, string httpMethod)
        {
            if (CandidatesByHttpMethod.TryGetValue(httpMethod, out var candidates))
            {
                foreach (var candidate in candidates)
                {
                    if (Enum.IsDefined(permissionGroup, candidate))
                    {
                        return (Enum)Enum.Parse(permissionGroup, candidate);
                    }
                }
            }

            return (Enum)Enum.Parse(permissionGroup, "FullControl");
        }
    }
}
