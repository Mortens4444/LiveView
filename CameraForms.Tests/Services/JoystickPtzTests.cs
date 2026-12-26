using LiveView.Core.Services;
using NUnit.Framework;
using System.Collections.Generic;

namespace CameraForms.Tests.Services
{
    [TestFixture]
    public class JoystickPtzTests
    {
        private List<string> sent;
        private JoystickPtz joystickPtz;

        [SetUp]
        public void SetUp()
        {
            sent = new List<string>();
            joystickPtz = new JoystickPtz(sent.Add);
        }

        [Test]
        public void AJoystickAtRestSendsNothing()
        {
            for (var i = 0; i < 10; i++)
            {
                joystickPtz.Update(0, 0);
            }

            Assert.That(sent, Is.Empty, "A stop would stop a camera that goes to a preset.");
        }

        [Test]
        public void AHeldDirectionIsSentOnceAndItsStopOnce()
        {
            joystickPtz.Update(600, 0);
            joystickPtz.Update(1500, 0);
            joystickPtz.Update(900, 0);
            joystickPtz.Update(0, 0);
            joystickPtz.Update(0, 0);

            Assert.That(sent, Is.EqualTo(new[] { "PanToEast", "StopPanAndTilt" }));
        }

        [Test]
        public void ANewDirectionIsSentWithoutAStop()
        {
            joystickPtz.Update(600, 0);
            joystickPtz.Update(-600, 0);

            Assert.That(sent, Is.EqualTo(new[] { "PanToEast", "PanToWest" }));
        }

        [TestCase(1, 0, "PanToEast")]
        [TestCase(-1, 0, "PanToWest")]
        [TestCase(0, 1, "TiltToNorth")]
        [TestCase(0, -1, "TiltToSouth")]
        [TestCase(1, 1, "PanToEastAndTiltToNorth")]
        [TestCase(-1, 1, "PanToWestAndTiltToNorth")]
        [TestCase(1, -1, "PanToEastAndTiltToSouth")]
        [TestCase(-1, -1, "PanToWestAndTiltToSouth")]
        public void TheStickMovesTheCameraInItsDirection(int right, int up, string expected)
        {
            joystickPtz.Update(right * 700, up * 700);

            Assert.That(sent, Is.EqualTo(new[] { expected }));
        }

        [TestCase(0, "TiltToNorth")]
        [TestCase(4500, "PanToEastAndTiltToNorth")]
        [TestCase(9000, "PanToEast")]
        [TestCase(13500, "PanToEastAndTiltToSouth")]
        [TestCase(18000, "TiltToSouth")]
        [TestCase(22500, "PanToWestAndTiltToSouth")]
        [TestCase(27000, "PanToWest")]
        [TestCase(31500, "PanToWestAndTiltToNorth")]
        public void TheHatMovesTheCameraAndItsReleaseStopsIt(int hat, string expected)
        {
            joystickPtz.Update(0, 0, hat);
            joystickPtz.Update(0, 0, hat);
            joystickPtz.Update(0, 0, JoystickPtz.HatAtRest);

            Assert.That(sent, Is.EqualTo(new[] { expected, "StopPanAndTilt" }));
        }

        [Test]
        public void TheStickIsStrongerThanTheHat()
        {
            joystickPtz.Update(-700, 0, 9000);

            Assert.That(sent, Is.EqualTo(new[] { "PanToWest" }));
        }

        [TestCase(65535)] // Some drivers give this at rest.
        [TestCase(36000)]
        public void AnInvalidHatValueIsRest(int hat)
        {
            joystickPtz.Update(0, 0, hat);

            Assert.That(sent, Is.Empty);
        }
    }
}
