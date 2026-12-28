using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Models.Dependencies;
using LiveView.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.IO;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class MapObjectPicturesTests
    {
        private readonly ICameraRepository cameraRepository = Substitute.For<ICameraRepository>();
        private readonly IVideoSourceRepository videoSourceRepository = Substitute.For<IVideoSourceRepository>();
        private readonly IAgentRepository agentRepository = Substitute.For<IAgentRepository>();

        [SetUp]
        public void SetUp()
        {
            cameraRepository.Select(5).Returns(new Camera { Id = 5, CameraName = "Gate", PermissionCamera = 1, StreamUrl = "http://127.0.0.1:1/" });
            cameraRepository.Select(6).Returns((Camera)null);
            cameraRepository.SelectAll().Returns(new ReadOnlyCollection<Camera>(Array.Empty<Camera>()));
            videoSourceRepository.Select(7).Returns(new VideoSource { Id = 7, AgentId = 8, Name = "Webcam" });
            agentRepository.Select(8).Returns(new Database.Models.Agent { Id = 8, ServerIp = "127.0.0.1" });
        }

        [TestCase(MapActionType.OpenCamera, 5)]
        [TestCase(MapActionType.GoToPreset, 5)]
        [TestCase(MapActionType.OpenVideoSource, 7)]
        public void APictureTellsThatTheUserHasNoPermission(MapActionType actionType, int id)
        {
            using (var source = CreatePictures(true).Open(actionType, id))
            {
                Assert.That(source.Message, Does.Contain("no permission"));
                using (var stream = new MemoryStream(source.Latest))
                using (var picture = new Bitmap(stream))
                {
                    Assert.That(picture.GetPixel(5, 100).ToArgb(), Is.Not.EqualTo(Color.Empty.ToArgb()));
                    Assert.That(picture.Width, Is.GreaterThan(picture.Height));
                }
            }
        }

        [Test]
        public void WithoutAUserOrACameraTheObjectHasItsOwnImage()
        {
            Assert.That(CreatePictures(false).Open(MapActionType.OpenCamera, 5), Is.Null, "nobody is logged in");
            Assert.That(CreatePictures(true).Open(MapActionType.OpenCamera, 6), Is.Null, "the camera has been deleted");
            Assert.That(CreatePictures(true).Open(MapActionType.OpenMap, 5), Is.Null);
        }

        private MapObjectPictures CreatePictures(bool isLoggedIn)
        {
            var permissionManager = new PermissionManager<User>();
            if (isLoggedIn)
            {
                permissionManager.Login(new Mtf.Permissions.Models.User<User> { Tag = new User { Id = 1 }, Groups = new List<Mtf.Permissions.Models.Group>() });
            }

            return new MapObjectPictures(new MapObjectPicturesDependencies(cameraRepository, videoSourceRepository, agentRepository, permissionManager, NullLogger<MapObjectPictures>.Instance));
        }
    }
}
