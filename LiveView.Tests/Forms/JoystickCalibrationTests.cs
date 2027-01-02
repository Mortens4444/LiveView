using LiveView.Forms;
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
    /// <summary>The joystick is calibrated in the general options, not in the Control Center.</summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class JoystickCalibrationTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void TheButtonNeedsThePermission(bool isAllowed)
        {
            var permissionManager = new PermissionManager<Database.Models.User>();
            permissionManager.Login(new User<Database.Models.User>
            {
                Username = "test",
                Tag = new Database.Models.User(),
                IndividualPermissions = new List<Permission>
                {
                    new Permission { PermissionGroup = typeof(JoystickManagementPermissions), PermissionValue = Convert.ToInt64(JoystickManagementPermissions.Calibrate), IsAllowed = isAllowed }
                }
            });
            var serviceProvider = Substitute.For<IServiceProvider>();
            serviceProvider.GetService(typeof(PermissionManager<Database.Models.User>)).Returns(permissionManager);

            using (var form = new GeneralOptionsForm(serviceProvider))
            {
                var page = form.Controls.Find("tpJoystick", true).Single();
                Assert.That(page.Controls["btnCalibrate"].Enabled, Is.EqualTo(isAllowed));
            }
        }
    }
}
