using Database.Enums;
using LiveView.Core.Services;
using Mtf.Permissions.Enums;
using NUnit.Framework;

namespace CameraForms.Tests.Services
{
    [TestFixture]
    public class PtzMessageFilterTests
    {
        private CameraManagementPermissions permissions;
        private PtzMessageFilter filter;

        [SetUp]
        public void SetUp()
        {
            permissions = CameraManagementPermissions.None;
            filter = new PtzMessageFilter(function => PtzPermission.MayUse(function, permission => (permissions & permission) == permission));
        }

        [TestCase("PanToEast", CameraManagementPermissions.Pan)]
        [TestCase("PanToWest", CameraManagementPermissions.Pan)]
        [TestCase("TiltToNorth", CameraManagementPermissions.Tilt)]
        [TestCase("TiltToSouth", CameraManagementPermissions.Tilt)]
        [TestCase("PanToWestAndTiltToSouth", CameraManagementPermissions.PanTilt)]
        [TestCase("ZoomIn", CameraManagementPermissions.ZoomIn)]
        [TestCase("ZoomOut", CameraManagementPermissions.ZoomOut)]
        [TestCase("MoveToPresetZero", CameraManagementPermissions.Preset)]
        public void AMoveNeedsThePermissionOfItsButton(string message, CameraManagementPermissions needed)
        {
            permissions = CameraManagementPermissions.FullControl & ~needed;
            Assert.That(filter.MaySend(message), Is.False);

            permissions = needed;
            Assert.That(filter.MaySend(message), Is.True);
        }

        [Test]
        public void WithoutAnyPermissionTheJoystickSendsNothing()
        {
            Assert.That(filter.MaySend("PanToEast"), Is.False);
            Assert.That(filter.MaySend("StopPanAndTilt"), Is.False, "The camera may be moved by somebody else, or it goes to a preset.");
        }

        [Test]
        public void TheStopOfAMoveIsSentAfterALogoutToo()
        {
            permissions = CameraManagementPermissions.Pan;
            Assert.That(filter.MaySend("PanToEast"), Is.True);

            permissions = CameraManagementPermissions.None;
            Assert.That(filter.MaySend("PanToEastAndTiltToNorth"), Is.False);
            Assert.That(filter.MaySend("StopPanAndTilt"), Is.True);
            Assert.That(filter.MaySend("StopPanAndTilt"), Is.False, "It was stopped already.");
        }

        [TestCase("Close")]
        [TestCase("")]
        [TestCase(null)]
        public void AnythingElseThanAPtzCommandIsNotFiltered(string message)
        {
            Assert.That(filter.MaySend(message), Is.True);
        }

        [Test]
        public void TheOtherCustomCommandsAreNeverAllowed()
        {
            Assert.That(PtzPermission.MayUse(CameraFunctionType.PTZ_Start_Vertical_Patrol, permission => true), Is.False);
        }
    }
}
