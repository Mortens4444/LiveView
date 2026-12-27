using Database.Interfaces;
using Database.Models;
using Database.Services;
using LiveView.Core.Dependencies;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LiveView.Core.Services
{
    public class PermissionSetter
    {
        /// <summary>The id of the selected user event for the programs started from now on (CameraApp, Sequence): they inherit it.</summary>
        public const string UserEventIdVariable = "LIVEVIEW_USER_EVENT_ID";

        private const int DefaultUserEventId = 1;

        private static UserEvent actualUserEvent;

        public static UserEvent ActualUserEvent
        {
            get => actualUserEvent;
            set
            {
                actualUserEvent = value;
                Environment.SetEnvironmentVariable(UserEventIdVariable, value?.Id.ToString(CultureInfo.InvariantCulture));
            }
        }

        public static int ActualUserEventId => ActualUserEvent?.Id ?? GetInheritedUserEventId();

        private readonly ICameraRepository cameraRepository;
        private readonly ICameraPermissionRepository cameraPermissionRepository;
        private readonly IPermissionRepository permissionRepository;
        private readonly IGroupMembersRepository groupMembersRepository;
        private readonly IOperationRepository operationRepository;

        public PermissionSetter(PermissionSetterDependencies permissionSetterDependencies)
        {
            cameraRepository = permissionSetterDependencies.CameraRepository;
            cameraPermissionRepository = permissionSetterDependencies.CameraPermissionRepository;
            permissionRepository = permissionSetterDependencies.PermissionRepository;
            groupMembersRepository = permissionSetterDependencies.GroupMembersRepository;
            operationRepository = permissionSetterDependencies.OperationRepository;
        }

        private static int GetInheritedUserEventId()
        {
            return Int32.TryParse(Environment.GetEnvironmentVariable(UserEventIdVariable), NumberStyles.None, CultureInfo.InvariantCulture, out var userEventId) && userEventId > 0
                ? userEventId
                : DefaultUserEventId;
        }

        public void SetGroups(Mtf.Permissions.Models.User<User> result)
        {
            if (result == null)
            {
                return;
            }

            result.Groups = new List<Mtf.Permissions.Models.Group>();
            var groupIds = groupMembersRepository.SelectWhere(new { UserId = result.Tag.Id }).Select(userGroup => userGroup.GroupId);
            foreach (var groupId in groupIds)
            {
                SetUserGroup(result, groupId, ActualUserEventId);
            }
        }

        private void SetUserGroup(Mtf.Permissions.Models.User<User> user, int groupId, int userEventId)
        {
            var group = new Mtf.Permissions.Models.Group { Id = groupId };
            var groupPermissions = permissionRepository.SelectWhere(new { GroupId = groupId, UserEventId = userEventId });
            var groupCameraPermissions = cameraPermissionRepository.SelectWhere(new { GroupId = groupId, UserEventId = userEventId });
            var operationIds = groupPermissions.Select(gp => gp.OperationId).ToList();
            var allowedCameraIds = groupCameraPermissions.Select(gcp => gcp.CameraId).ToList();
            var operations = operationRepository.SelectWhere(new { Ids = operationIds });
            // In in-memory mode (no database) camera permissions are not used: every group may view every camera.
            var cameras = DatabaseInitializer.IsInMemoryStorage
                ? cameraRepository.SelectAll()
                : cameraRepository.SelectAll().Where(c => allowedCameraIds.Contains(c.Id));
            var permissionType = typeof(CameraManagementPermissions);
            var assembly = permissionType.Assembly;

            foreach (var camera in cameras)
            {
                Type cameraGroupEnumType;
                object cameraPermissionValue;
                try
                {
                    cameraGroupEnumType = assembly.GetType($"{permissionType.Namespace}.{PermissionManager.GetCameraGroupPermissionName(camera.PermissionCamera)}");
                    cameraPermissionValue = PermissionManager.GetCameraPermissionValue(camera.PermissionCamera);
                }
                catch (ArgumentException ex)
                {
                    // Nobody can view this camera, but the members of the group must be able to log in.
                    Console.Error.WriteLine($"The permission number {camera.PermissionCamera} of camera {camera} is not valid: {ex.Message}");
                    continue;
                }

                if ((cameraGroupEnumType != null) && (cameraPermissionValue != null))
                {
                    group.Permissions.Add(new Mtf.Permissions.Models.Permission
                    {
                        PermissionGroup = cameraGroupEnumType,
                        PermissionValue = Convert.ToInt64(cameraPermissionValue)
                    });
                }
            }

            foreach (var operation in operations)
            {
                var enumType = assembly.GetType($"{permissionType.Namespace}.{operation.PermissionGroup}");
                if (enumType != null && Enum.IsDefined(enumType, operation.PermissionValue))
                {
                    var enumValue = Enum.Parse(enumType, operation.PermissionValue);

                    group.Permissions.Add(new Mtf.Permissions.Models.Permission
                    {
                        PermissionGroup = enumType,
                        PermissionValue = Convert.ToInt64(enumValue)
                    });
                }
            }
            user.Groups.Add(group);
        }
    }
}
