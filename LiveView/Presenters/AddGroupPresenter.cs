using Database.Interfaces;
using Database.Models;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Core.Services;
using LiveView.Models.Dependencies;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using Mtf.Extensions.Interfaces;
using Mtf.LanguageService;
using Mtf.MessageBoxes.Enums;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class AddGroupPresenter : BasePresenter
    {
        /// <summary>The name of the group of the cameras in both lists: an item that is added to the other list looks for the group with the same name.</summary>
        private const string Cameras = "Cameras";
        private const int CameraIconIndex = 1;
        private const int OperationIconIndex = 0;

        /// <summary>The event created with the database (InsertInitialData.sql). Deleting it would delete every permission that belongs to it.</summary>
        private const int DefaultUserEventId = 1;

        private IAddGroupView view;
        private readonly IGroupRepository groupRepository;
        private readonly IUserEventRepository userEventRepository;
        private readonly IOperationRepository operationRepository;
        private readonly ICameraRepository cameraRepository;
        private readonly IPermissionRepository permissionRepository;
        private readonly ICameraPermissionRepository cameraPermissionRepository;
        private readonly ILogger<AddGroup> logger;
        private readonly PermissionManager<User> permissionManager;

        public AddGroupPresenter(AddGroupPresenterDependencies dependencies)
            : base(dependencies)
        {
            groupRepository = dependencies.GroupRepository;
            userEventRepository = dependencies.UserEventRepository;
            operationRepository = dependencies.OperationRepository;
            cameraRepository = dependencies.CameraRepository;
            permissionRepository = dependencies.PermissionRepository;
            cameraPermissionRepository = dependencies.CameraPermissionRepository;
            logger = dependencies.Logger;
            permissionManager = dependencies.PermissionManager;
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IAddGroupView;
        }

        public void CreateOrModifyGroup()
        {
            try
            {
                var group = view.GetGroup();
                if (String.IsNullOrWhiteSpace(group.Name))
                {
                    ShowError("The group name cannot be empty.");
                    return;
                }

                // The form requires only one of the two permissions.
                var requiredPermission = group.Id == 0 ? GroupManagementPermissions.Create : GroupManagementPermissions.Update;
                if (permissionManager.HasPermission(requiredPermission) != AccessResult.Allowed)
                {
                    var message = Lng.FormattedElem(group.Id == 0 ? "User '{0}' has no permission to create group." : "User '{0}' has no permission to modify group.", args: permissionManager.CurrentUser);
                    logger.LogError(message);
                    ShowError(message);
                    return;
                }

                if (group.Id != 0)
                {
                    var existingGroup = groupRepository.Select(group.Id);
                    existingGroup.OtherInformation = group.OtherInformation;
                    existingGroup.Name = group.Name;
                    groupRepository.Update(existingGroup);
                }
                else
                {
                    var id = groupRepository.InsertAndReturnId<int>(group);
                    group.Id = id;
                    view.Group = group;
                }
            }
            catch (Exception ex)
            {
                logger.LogExceptionAndShowErrorBox(ex, "An error occurred while saving the group.");
            }
        }

        public override void Load()
        {
            view.CbEvents.AddItemsAndSelectFirst(userEventRepository.SelectAll());
        }

        public void LoadForEvent(long userEventId)
        {
            LoadAvailableCameras(userEventId);
            LoadAvailableOperations(userEventId);

            LoadCurrentCameraPermissions(userEventId);
            LoadCurrentOperationPermissions(userEventId);
        }

        private void LoadAvailableOperations(long userEventId)
        {
            var operations = view.ParentGroup != null && view.ParentGroup.ParentGroupId != null ? operationRepository.SelectGroupOperations(view.ParentGroup.Id, userEventId) : operationRepository.SelectAll();
            AddOperationsToListView(operations, view.LvAvailableOperationsAndCameras);
        }

        private void LoadCurrentOperationPermissions(long userEventId)
        {
            var operations = view.Group != null ? operationRepository.SelectGroupOperations(view.Group.Id, userEventId) : new ReadOnlyCollection<Operation>(Array.Empty<Operation>());
            AddOperationsToListView(operations, view.LvOperationsAndCameras);
        }

        private void LoadAvailableCameras(long userEventId)
        {
            view.LvAvailableOperationsAndCameras.AddItems(cameraRepository.SelectAll(),
                camera => new ListViewItem($"{camera.ServerDisplayName} - {camera.CameraName}", CameraIconIndex)
                {
                    Tag = camera,
                    ToolTipText = camera.Guid,
                    Group = view.LvAvailableOperationsAndCameras.Groups[Cameras]
                });
        }

        private void LoadCurrentCameraPermissions(long userEventId)
        {
            var cameras = view.Group != null ? cameraRepository.SelectGroupCameras(view.Group.Id, userEventId) : new ReadOnlyCollection<Camera>(Array.Empty<Camera>());
            view.LvOperationsAndCameras.AddItems(cameras,
                camera => new ListViewItem($"{camera.ServerDisplayName} - {camera.CameraName}", CameraIconIndex)
                {
                    Tag = camera,
                    ToolTipText = camera.Guid,
                    Group = view.LvOperationsAndCameras.Groups[Cameras]
                });
        }

        private static void AddOperationsToListView(ReadOnlyCollection<Operation> operations, ListView listView)
        {
            foreach (var operation in operations)
            {
                var groupName = operation.PermissionGroup;
                var formattedGroupName = Lng.Elem(TypeNameFormatter.ToReadableFormat(groupName));
                var permissionGroup = listView.Groups
                    .Cast<ListViewGroup>()
                    .FirstOrDefault(g => g.Name == groupName);

                if (permissionGroup == null)
                {
                    permissionGroup = new ListViewGroup(formattedGroupName, HorizontalAlignment.Left)
                    {
                        Name = groupName
                    };
                    listView.Groups.Add(permissionGroup);
                }
                var listViewItem = new ListViewItem(Lng.Elem(TypeNameFormatter.ToReadableFormat(operation.PermissionValue)), OperationIconIndex)
                {
                    Group = permissionGroup,
                    Tag = operation
                };
                listView.Items.Add(listViewItem);
            }
        }

        public void AddAllOperationsAndCameras()
        {
            AddAllItemsFromListViewToAnother(view.LvAvailableOperationsAndCameras, view.LvOperationsAndCameras, (item) => view.OperationsAndCamerasHasElementWithId((IHaveId<int>)item.Tag));
        }

        public void AddSelectedOperationsAndCameras()
        {
            AddSelectedItemsFromListViewToAnother(view.LvAvailableOperationsAndCameras, view.LvOperationsAndCameras, (item) => view.OperationsAndCamerasHasElementWithId((IHaveId<int>)item.Tag));
        }

        public void CreateEvent()
        {
            try
            {
                var userEvent = view.GetUserEvent();
                if (String.IsNullOrWhiteSpace(userEvent.Name))
                {
                    ShowError("The event name cannot be empty.");
                    return;
                }

                var existingUserEvent = userEventRepository.GetByName(userEvent.Name);
                if (existingUserEvent != null)
                {
                    ShowError("An event with this name already exists.");
                    return;
                }

                userEventRepository.Insert(userEvent);
                view.CbEvents.AddItemsAndSelectFirst(userEventRepository.SelectAll());
                Globals.OnUserEventsChanged();
            }
            catch (Exception ex)
            {
                logger.LogExceptionAndShowErrorBox(ex, "An error occurred while saving the event.");
            }
        }

        public void DeleteEvent()
        {
            if (!ShowConfirm("Are you sure you want to delete this event?", Decide.No))
            {
                return;
            }

            try
            {
                var userEvent = userEventRepository.GetByName(view.GetUserEvent().Name);
                if (userEvent == null)
                {
                    ShowError("No event has been selected.");
                    return;
                }

                if (userEvent.Id == DefaultUserEventId)
                {
                    ShowError("The default event cannot be deleted: the permissions of the groups belong to it.");
                    return;
                }

                userEventRepository.Delete(userEvent.Id);
                view.CbEvents.AddItemsAndSelectFirst(userEventRepository.SelectAll());
                Globals.OnUserEventsChanged();
            }
            catch (Exception ex)
            {
                logger.LogExceptionAndShowErrorBox(ex, "An error occurred while deleting the event.");
            }
        }

        public void ModifyEvent()
        {
            try
            {
                var userEvent = view.GetUserEvent();
                if (String.IsNullOrWhiteSpace(userEvent.Name))
                {
                    ShowError("The event name cannot be empty.");
                    return;
                }

                var existingUserEvent = userEventRepository.GetByName(userEvent.Name);
                if (existingUserEvent == null)
                {
                    ShowError("The event not exists.");
                    return;
                }

                existingUserEvent.Note = userEvent.Note;
                userEventRepository.Update(existingUserEvent);
                Globals.OnUserEventsChanged();
            }
            catch (Exception ex)
            {
                logger.LogExceptionAndShowErrorBox(ex, "An error occurred while saving the event.");
            }
        }

        public void RemoveAllOperationsAndCameras()
        {
            view.RemoveAllItem(view.LvOperationsAndCameras);
        }

        public void RemoveSelectedOperationsAndCameras()
        {
            view.RemoveSelectedItems(view.LvOperationsAndCameras);
        }

        public void SavePermissions()
        {
            //long userEventId;
            //if (view.CbEvents.SelectedItem is UserEvent selectedUserEvent)
            //{
            //    userEventId = selectedUserEvent.Id;
            //}
            //else
            //{
            //    ShowError("Select an event first.");
            //    return;
            //}

            if (view.ParentGroup == null)
            {
                ShowError("Built-in developer group cannot be modified.");
                return;
            }

            var group = view.GetGroup();
            if (group.Id == 0)
            {
                ShowError("The group not exists.");
                return;
            }

            var existingGroup = groupRepository.Select(group.Id);
            
            var userEvent = view.GetUserEvent();
            var existingUserEvent = userEventRepository.GetByName(userEvent.Name);
            if (existingUserEvent == null)
            {
                ShowError("The event not exists.");
                return;
            }

            groupRepository.DeleteGroupPermissions(group.Id, existingUserEvent.Id);
            foreach (ListViewItem item in view.LvOperationsAndCameras.Items)
            {
                if (item.Tag is Operation operation)
                {
                    permissionRepository.Insert(new Permission
                    {
                        GroupId = existingGroup.Id,
                        OperationId = operation.Id,
                        UserEventId = existingUserEvent.Id
                    });
                }
                else if (item.Tag is Camera camera)
                {
                    cameraPermissionRepository.Insert(new CameraPermission
                    {
                        GroupId = existingGroup.Id,
                        CameraId = camera.Id,
                        UserEventId = existingUserEvent.Id
                    });
                }
            }
            logger.LogInfo(PermissionManagementPermissions.Update, "Permission has been changed for group {0}.", group.Name);
            Globals.OnCameraAccessChanged();
        }

        public void SelectAllCameras()
        {
            view.LvAvailableOperationsAndCameras.Groups[Cameras]?.SelectAll();
        }

        public void SelectAllOperations()
        {
            var enums = PermissionEnumProviders.Get();
            foreach (var enumType in enums)
            {
                // There is no group for the operations the parent group has no permission for.
                view.LvAvailableOperationsAndCameras.Groups[enumType.Name]?.SelectAll();
            }
        }
    }
}
