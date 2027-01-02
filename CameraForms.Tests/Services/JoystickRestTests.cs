using LiveView.Core.Services;
using NUnit.Framework;

namespace CameraForms.Tests.Services
{
    [TestFixture]
    public class JoystickRestTests
    {
        private const int Middle = 32767;

        [Test]
        public void ReachedWhenTheJoystickHasStoodStillLongEnough()
        {
            var rest = new JoystickRest();
            for (var i = 1; i < JoystickRest.NeededReadings; i++)
            {
                Assert.That(rest.Add(Middle + i, Middle - i), Is.False);
            }

            Assert.That(rest.Add(Middle, Middle), Is.True);
        }

        [Test]
        public void AMoveStartsTheWaitingAgain()
        {
            var rest = new JoystickRest();
            for (var i = 1; i < JoystickRest.NeededReadings; i++)
            {
                _ = rest.Add(Middle, Middle);
            }

            Assert.That(rest.Add(Middle, 0), Is.False);
            for (var i = 2; i < JoystickRest.NeededReadings; i++)
            {
                Assert.That(rest.Add(Middle, 0), Is.False);
            }

            Assert.That(rest.Add(Middle, 0), Is.True);
        }

        [Test]
        public void AWheelThatTurnsSlowlyIsNotAtRest()
        {
            var rest = new JoystickRest();
            for (var position = 0; position < 65536; position += JoystickRest.Tolerance / 4)
            {
                Assert.That(rest.Add(position, Middle), Is.False);
            }
        }

        [Test]
        public void OnceReachedItStaysSo()
        {
            var rest = new JoystickRest();
            for (var i = 0; i < JoystickRest.NeededReadings; i++)
            {
                _ = rest.Add(Middle, Middle);
            }

            Assert.That(rest.Add(0, 65535), Is.True);
        }
    }
}
