using CameraForms.Dto;
using CameraForms.Interfaces;
using LiveView.Core.Dto;
using LiveView.Core.Interfaces;
using LiveView.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NUnit.Framework;
using System.Drawing;

namespace CameraForms.Tests.Dto
{
    [TestFixture]
    public class CameraLaunchContextTests
    {
        [Test]
        public void ACameraInAGridCellHasNoDisplay()
        {
            var context = new CameraLaunchContext(null) { Rectangle = new Rectangle(0, 0, 320, 240) };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(context.IsInRectangle, Is.True);
                Assert.That(context.GetDisplay(), Is.Null);
                Assert.That(context.GetOsd(), Is.Null);
            }
        }

        [Test]
        public void AFullScreenCameraIsOnItsDisplay()
        {
            var display = new DisplayDto { CanShowFullscreen = true };
            var displayProvider = Substitute.For<IDisplayProvider>();
            displayProvider.GetDisplay(2).Returns(display);
            using (var serviceProvider = new ServiceCollection().AddSingleton(displayProvider).BuildServiceProvider())
            {
                var context = new CameraLaunchContext(serviceProvider) { DisplayId = 2 };

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(context.IsInRectangle, Is.False);
                    Assert.That(context.GetDisplay(), Is.SameAs(display));
                    Assert.That(context.GetOsd().Osd, Is.True);
                }
            }
        }
    }
}
