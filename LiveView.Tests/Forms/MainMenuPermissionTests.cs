using LiveView.Forms;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Models;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace LiveView.Tests.Forms
{
    /// <summary>Which permission opens the windows of the main menu. The same attributes enable the menu items and are checked at the click.</summary>
    [TestFixture]
    public class MainMenuPermissionTests
    {
        private static IEnumerable<TestCaseData> MenuItems()
        {
            yield return Item("TsmiServerAndCameraManagement_Click", ServerManagementPermissions.Select);
            yield return Item("TsmiServerAndCameraManagement_Click", CameraManagementPermissions.Select);
            yield return Item("TsmiGridManagement_Click", GridManagementPermissions.Select);
            yield return Item("TsmiSequentialChains_Click", SequenceManagementPermissions.Select);
            yield return Item("TsmiTemplates_Click", TemplateManagementPermissions.Select);
            yield return Item("TsmiUserAndGroupManagement_Click", UserManagementPermissions.Select, GroupManagementPermissions.Select);
            yield return Item("TsmiProfile_Click", UserManagementPermissions.Select);
            yield return Item("TsmiDisplaySettings_Click", DisplayManagementPermissions.Select);
            yield return Item("TsmiInputOutputPortsSettings_Click", IODeviceManagementPermissions.Select);
            yield return Item("TsmiMapCreator_Click", MapManagementPermissions.Select);
            yield return Item("TsmiSynchronView_Click", CameraManagementPermissions.SyncronView);
            yield return Item("TsmiSynchronView_Click", CameraManagementPermissions.Play);
        }

        [TestCaseSource(nameof(MenuItems))]
        public void TheWindowOpensWithThePermissionToView(string handler, Enum[] permissions)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(MayOpen(handler, permissions), Is.True);
                Assert.That(MayOpen(handler, permissions.Skip(1).ToArray()), Is.False, "One of the permissions is missing.");
            }
        }

        [Test]
        public void ThePermissionsOfTheOwnProfileDoNotOpenTheOtherUsers()
        {
            Assert.That(MayOpen("TsmiUserAndGroupManagement_Click", UserManagementPermissions.Select | UserManagementPermissions.Update), Is.False);
        }

        private static TestCaseData Item(string handler, params Enum[] permissions)
        {
            return new TestCaseData(handler, permissions).SetArgDisplayNames(handler, String.Join(" + ", permissions.Select(permission => $"{permission.GetType().Name}.{permission}")));
        }

        /// <summary>The same rule as in PermissionManager: every RequirePermission and any of the RequireAnyPermission attributes.</summary>
        private static bool MayOpen(string handler, params Enum[] permissions)
        {
            var user = new User
            {
                IndividualPermissions = permissions.Select(permission => new Permission
                {
                    PermissionGroup = permission.GetType(),
                    PermissionValue = Convert.ToInt64(permission),
                    IsAllowed = true
                }).ToList()
            };
            var method = typeof(MainForm).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic);
            var required = method.GetCustomAttributes<RequirePermissionAttribute>().ToList();
            var requiredAny = method.GetCustomAttributes<RequireAnyPermissionAttribute>().ToList();
            Assert.That(required.Count + requiredAny.Count, Is.Positive);
            return required.All(user.HasPermission) && (requiredAny.Count == 0 || requiredAny.Any(user.HasPermission));
        }
    }
}
