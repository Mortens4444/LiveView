using CameraForms.Interfaces;
using CameraForms.Services;
using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Core.Dto;
using NSubstitute;
using NUnit.Framework;
using System.Collections.ObjectModel;

namespace CameraForms.Tests.Services
{
    /// <summary>Without a LiveView server and without a window.</summary>
    [TestFixture]
    public class FullScreenCameraCredentialsTests
    {
        [Test]
        public void ThePlaceholdersOfTheCommandsAreReplacedWithTheCredentialsOfTheCamera()
        {
            var camera = new Camera
            {
                Id = 42,
                EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt("admin"),
                EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt("p&ss")
            };
            var cameraFunctionRepository = Substitute.For<ICameraFunctionRepository>();
            cameraFunctionRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<CameraFunction>(new[]
            {
                new CameraFunction { FunctionId = CameraFunctionType.PTZ_Up, FunctionCallback = "http://10.0.0.2/up?user={username}&pwd={password}" },
                new CameraFunction { FunctionId = CameraFunctionType.PTZ_Stop, FunctionCallback = "http://10.0.0.2/stop" }
            }));

            using (var handler = new FullScreenCameraMessageHandler(1, camera.Id, camera, null, new DisplayDto(), CameraMode.MortoGraphy, cameraFunctionRepository, Substitute.For<ICameraRegister>()))
            using (Assert.EnterMultipleScope())
            {
                Assert.That(handler.PtzUp.FunctionCallback, Is.EqualTo("http://10.0.0.2/up?user=admin&pwd=p%26ss"));
                Assert.That(handler.PtzStop.FunctionCallback, Is.EqualTo("http://10.0.0.2/stop"));
            }
        }
    }
}
