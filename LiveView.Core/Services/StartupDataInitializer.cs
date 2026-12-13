using Database.Interfaces;
using Database.Models;
using LiveView.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Mtf.Extensions;
using System;

namespace LiveView.Core.Services
{
    /// <summary>
    /// Fills the tables whose content comes from the running machine and the application itself, not from the user:
    /// the displays of this computer and the permission operations (granted to the built-in groups).
    /// LiveView calls it at every start. In in-memory mode the applications started by LiveView (CameraApp...)
    /// call it too, because they have their own, empty in-memory storage.
    /// </summary>
    public static class StartupDataInitializer
    {
        public static void Initialize(IServiceProvider serviceProvider)
        {
            FillOrUpdateDisplaysTable(serviceProvider);
            FillOperationsTable(serviceProvider);
        }

        public static void FillOrUpdateDisplaysTable(IServiceProvider serviceProvider)
        {
            var displayRepository = serviceProvider.GetRequiredService<IDisplayRepository>();
            var displayManager = serviceProvider.GetRequiredService<IDisplayManager>();
            foreach (var display in displayManager.GetAll())
            {
                displayRepository.Insert(display.ToModel());
            }
        }

        public static void FillOperationsTable(IServiceProvider serviceProvider)
        {
            var operationRepository = serviceProvider.GetRequiredService<IOperationRepository>();
            var permissionRepository = serviceProvider.GetRequiredService<IPermissionRepository>();
            if (operationRepository.HasAnyRow())
            {
                return;
            }

            foreach (var enumType in PermissionEnumProviders.Get())
            {
                foreach (var value in EnumExtensions.GetIndividualValues(enumType))
                {
                    var valueStr = value.ToString();
                    var operation = new Operation
                    {
                        Id = UniqueIdGenerator.Get(String.Concat(enumType.Name, valueStr)),
                        PermissionGroup = enumType.Name,
                        PermissionValue = valueStr
                    };
                    operationRepository.Insert(operation);
                    permissionRepository.Insert(new Permission
                    {
                        OperationId = operation.Id,
                        GroupId = 1,
                        UserEventId = 1,
                    });
                    permissionRepository.Insert(new Permission
                    {
                        OperationId = operation.Id,
                        GroupId = 2,
                        UserEventId = 1,
                    });
                }
            }
        }
    }
}
