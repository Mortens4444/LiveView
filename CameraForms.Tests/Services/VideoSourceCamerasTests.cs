using CameraForms.Services;
using Database.Interfaces;
using Database.Models;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace CameraForms.Tests.Services
{
    [TestFixture]
    public class VideoSourceCamerasTests
    {
        private const string ServerIp = "192.168.0.10";
        private const string VideoSourceName = "USB Camera";

        private ICameraRepository cameraRepository;
        private IVideoSourceRepository videoSourceRepository;

        [SetUp]
        public void SetUp()
        {
            cameraRepository = Substitute.For<ICameraRepository>();
            cameraRepository.SelectAll().Returns(new ReadOnlyCollection<Camera>(new[]
            {
                new Camera { Id = 1, StreamUrl = "192.168.0.10|usb camera" },
                new Camera { Id = 2, StreamUrl = "192.168.0.11|USB Camera" },
                new Camera { Id = 3, VideoSourceId = 5 },
                new Camera { Id = 4, VideoSourceId = 6 },
                new Camera { Id = 5 }
            }));
            videoSourceRepository = Substitute.For<IVideoSourceRepository>();
        }

        [Test]
        public void TheCamerasOfTheVideoSourceAreFoundByTheirUrlAndByTheirVideoSource()
        {
            videoSourceRepository.SelectVideoSourceAndAgentInfoByName(ServerIp, VideoSourceName).Returns(Tuple.Create(new Agent(), new VideoSource { Id = 5 }));

            Assert.That(Select(), Is.EqualTo(new[] { 1, 3 }));
        }

        [Test]
        public void ACameraWithoutVideoSourceIsNotFoundWhenTheAgentIsUnknown()
        {
            videoSourceRepository.SelectVideoSourceAndAgentInfoByName(ServerIp, VideoSourceName).Returns((Tuple<Agent, VideoSource>)null);

            Assert.That(Select(), Is.EqualTo(new[] { 1 }));
        }

        [Test]
        public void ThePermissionOfAnyOfTheCamerasIsEnough()
        {
            var permissionManager = CreatePermissionManager();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(VideoSourceCameras.MayView(permissionManager, Cameras(2, 1), null), Is.True);
                Assert.That(VideoSourceCameras.MayView(permissionManager, Cameras(2, 3), null), Is.False);
            }
        }

        [TestCase(CameraManagementPermissions.Create, true)]
        [TestCase(CameraManagementPermissions.Update, true)]
        [TestCase(CameraManagementPermissions.Select | CameraManagementPermissions.OpenFullScreen, false)]
        [TestCase(CameraManagementPermissions.None, false)]
        public void AVideoSourceWithoutCameraIsShownOnlyToWhoMayManageTheCameras(CameraManagementPermissions permissions, bool expected)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(VideoSourceCameras.MayView(CreatePermissionManager(permissions), Cameras(), null), Is.EqualTo(expected), "full screen");
                Assert.That(VideoSourceCameras.MayView(CreatePermissionManager(permissions), Cameras(), new GridCamera()), Is.EqualTo(expected), "video source in a grid cell");
                Assert.That(VideoSourceCameras.MayView(CreatePermissionManager(permissions), Cameras(), new GridCamera { CameraId = 9 }), Is.False, "the camera of the grid cell is not found");
                Assert.That(VideoSourceCameras.MayView(CreatePermissionManager(permissions), Cameras(2), null), Is.False, "the permission of its camera is required");
                Assert.That(VideoSourceCameras.MayView(new PermissionManager<User>(), Cameras(), null), Is.False, "nobody is logged in");
            }
        }

        private int[] Select()
        {
            return VideoSourceCameras.Select(cameraRepository, videoSourceRepository, ServerIp, VideoSourceName).Select(camera => camera.Id).ToArray();
        }

        private static List<Camera> Cameras(params int[] permissionNumbers)
        {
            return permissionNumbers.Select(permissionNumber => new Camera { PermissionCamera = permissionNumber }).ToList();
        }

        private static PermissionManager<User> CreatePermissionManager(CameraManagementPermissions cameraManagementPermissions = CameraManagementPermissions.None)
        {
            var permissionManager = new PermissionManager<User>();
            permissionManager.Login(new Mtf.Permissions.Models.User<User>
            {
                Groups = new List<Mtf.Permissions.Models.Group>
                {
                    new Mtf.Permissions.Models.Group
                    {
                        Permissions = new List<Mtf.Permissions.Models.Permission>
                        {
                            new Mtf.Permissions.Models.Permission
                            {
                                PermissionGroup = typeof(CameraGroupPermissions_001_060),
                                PermissionValue = (long)CameraGroupPermissions_001_060.Camera_001
                            },
                            new Mtf.Permissions.Models.Permission
                            {
                                PermissionGroup = typeof(CameraManagementPermissions),
                                PermissionValue = (long)cameraManagementPermissions
                            }
                        }
                    }
                }
            });
            return permissionManager;
        }
    }
}
