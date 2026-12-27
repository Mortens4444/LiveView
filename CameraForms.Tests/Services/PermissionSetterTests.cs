using Database.Interfaces;
using Database.Models;
using LiveView.Core.Dependencies;
using LiveView.Core.Services;
using Mtf.Permissions.Enums;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.ObjectModel;
using System.Linq;

namespace CameraForms.Tests.Services
{
    [TestFixture]
    [NonParallelizable]
    public class PermissionSetterTests
    {
        private UserEvent originalUserEvent;

        [SetUp]
        public void SetUp()
        {
            originalUserEvent = PermissionSetter.ActualUserEvent;
        }

        [TearDown]
        public void TearDown()
        {
            PermissionSetter.ActualUserEvent = originalUserEvent;
        }

        [Test]
        public void TheStartedProgramsInheritTheUserEvent()
        {
            PermissionSetter.ActualUserEvent = new UserEvent { Id = 3 };

            using (Assert.EnterMultipleScope())
            {
                Assert.That(PermissionSetter.ActualUserEventId, Is.EqualTo(3));
                Assert.That(Environment.GetEnvironmentVariable(PermissionSetter.UserEventIdVariable), Is.EqualTo("3"));
            }
        }

        [TestCase("4", 4)]
        [TestCase("0", 1)]
        [TestCase("-4", 1)]
        [TestCase("four", 1)]
        [TestCase(null, 1)]
        public void AProgramStartedByLiveViewUsesTheInheritedUserEvent(string inherited, int expected)
        {
            PermissionSetter.ActualUserEvent = null;
            Environment.SetEnvironmentVariable(PermissionSetter.UserEventIdVariable, inherited);

            Assert.That(PermissionSetter.ActualUserEventId, Is.EqualTo(expected));
        }

        [Test]
        public void ACameraWithAnInvalidPermissionNumberDoesNotPreventTheLogin()
        {
            var user = new Mtf.Permissions.Models.User<User> { Tag = new User { Id = 1 } };

            CreatePermissionSetter(new Camera { Id = 1, PermissionCamera = 0 }, new Camera { Id = 2, PermissionCamera = 1 }).SetGroups(user);

            Assert.That(user.HasCameraPermission(1), Is.EqualTo(AccessResult.Allowed));
            Assert.That(user.HasCameraPermission(2), Is.Not.EqualTo(AccessResult.Allowed));
        }

        /// <summary>With Mtf.Permissions 6.0.13 the numbers 70 and 370 and every multiple of 60 could not be used.</summary>
        [Test]
        public void EveryPermissionNumberBelongsToItsOwnCamera()
        {
            var user = new Mtf.Permissions.Models.User<User> { Tag = new User { Id = 1 } };
            var permitted = Enumerable.Range(1, 600).Where(number => number % 10 == 0 || number % 7 == 0).ToArray();

            CreatePermissionSetter(permitted.Select(number => new Camera { Id = 1000 + number, PermissionCamera = number }).ToArray()).SetGroups(user);

            Assert.That(Enumerable.Range(1, 600).Where(number => CameraPermissionChecker.MayView(user, new Camera { PermissionCamera = number })), Is.EqualTo(permitted));
        }

        private static PermissionSetter CreatePermissionSetter(params Camera[] cameras)
        {
            var cameraRepository = Substitute.For<ICameraRepository>();
            cameraRepository.SelectAll().Returns(new ReadOnlyCollection<Camera>(cameras));
            var groupMembersRepository = Substitute.For<IGroupMembersRepository>();
            groupMembersRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<GroupMember>(new[] { new GroupMember { GroupId = 5, UserId = 1 } }));
            var cameraPermissionRepository = Substitute.For<ICameraPermissionRepository>();
            cameraPermissionRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<CameraPermission>(
                cameras.Select(camera => new CameraPermission { CameraId = camera.Id, GroupId = 5 }).ToList()));
            var permissionRepository = Substitute.For<IPermissionRepository>();
            permissionRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<Permission>(Array.Empty<Permission>()));
            var operationRepository = Substitute.For<IOperationRepository>();
            operationRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<Operation>(Array.Empty<Operation>()));

            return new PermissionSetter(new PermissionSetterDependencies(cameraRepository, cameraPermissionRepository, permissionRepository, operationRepository, groupMembersRepository));
        }
    }
}
