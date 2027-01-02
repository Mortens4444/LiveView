using Database.Models;
using LiveView.Forms;
using Microsoft.Extensions.DependencyInjection;
using Mtf.HardwareKey.Enums;
using Mtf.HardwareKey.Interfaces;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Models;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace LiveView.Tests.Forms
{
    /// <summary>The window is created, but not shown.</summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class Kbd300ASimulatorPermissionTests
    {
        private ISltHardwareKey originalKey;

        [SetUp]
        public void SetUp()
        {
            originalKey = Globals.HardwareKey;
            Globals.HardwareKey = Substitute.For<ISltHardwareKey>();
            Globals.HardwareKey.LiveViewEdition.Returns(Enum.GetValues<LiveViewEdition>().First(edition => edition != LiveViewEdition.Basic));
        }

        [TearDown]
        public void TearDown()
        {
            Globals.HardwareKey = originalKey;
        }

        [TestCase(CameraManagementPermissions.PTZ, false, false)]
        [TestCase(CameraManagementPermissions.PTZ | CameraManagementPermissions.Preset, true, false)]
        [TestCase(CameraManagementPermissions.PTZ | CameraManagementPermissions.Pattern, false, true)]
        public void ThePresetAndThePatternButtonNeedTheirOwnPermission(CameraManagementPermissions permissions, bool preset, bool pattern)
        {
            var permissionManager = new PermissionManager<Database.Models.User>();
            permissionManager.Login(new User<Database.Models.User>
            {
                Tag = new Database.Models.User { Id = 1 },
                IndividualPermissions = new List<Mtf.Permissions.Models.Permission>
                {
                    new Mtf.Permissions.Models.Permission { PermissionGroup = typeof(CameraManagementPermissions), PermissionValue = (long)permissions, IsAllowed = true }
                }
            });
            using (var services = new ServiceCollection().AddSingleton(permissionManager).BuildServiceProvider())
            using (var simulator = new KBD300ASimulator(services))
            {
                Assert.That(simulator.Controls.Find("Btn_Preset", true).Single().Enabled, Is.EqualTo(preset));
                Assert.That(simulator.Controls.Find("Btn_Pattern", true).Single().Enabled, Is.EqualTo(pattern));
            }
        }
    }
}
