using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Models.VideoServer;
using LiveView.Presenters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LiveView.Tests.Presenters
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class SmallPresenterFixTests
    {
        private static readonly Rectangle PrimaryScreen = new Rectangle(0, 0, 1920, 1040);

        private IGeneralOptionsRepository generalOptionsRepository;

        [SetUp]
        public void SetUp()
        {
            generalOptionsRepository = Substitute.For<IGeneralOptionsRepository>();
            generalOptionsRepository.SelectAll().Returns(new ReadOnlyCollection<GeneralOption>(new List<GeneralOption>()));
        }

        [TestCase(100, 200, 100, 200)]
        [TestCase(-900, 200, 0, 0)]
        [TestCase(2000, 200, 0, 0)]
        [TestCase(-500, 200, -500, 200)]
        public void AWindowOfARemovedScreenIsShownOnThePrimaryOne(int x, int y, int expectedX, int expectedY)
        {
            var location = BasePresenter.GetVisibleLocation(new Rectangle(x, y, 800, 600), new[] { PrimaryScreen }, PrimaryScreen);

            Assert.That(location, Is.EqualTo(new Point(expectedX, expectedY)));
        }

        [Test]
        public void EveryExportedCameraCommandCanBeImported()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(CameraPropertiesPresenter.GetFunctionType("Move PTZ up"), Is.EqualTo(CameraFunctionType.PTZ_Up));
                foreach (var functionType in Enum.GetValues<CameraFunctionType>())
                {
                    Assert.That(CameraPropertiesPresenter.GetFunctionType(functionType.ToString()), Is.EqualTo(functionType));
                }
                Assert.That(() => CameraPropertiesPresenter.GetFunctionType("something else"), Throws.TypeOf<FormatException>());
            }
        }

        [Test]
        public void ThePointOfTheVncWindowIsScaledToTheRemoteScreen()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(VncClientForm.GetScreenLocation(new Point(400, 225), new Size(800, 450), new Size(1920, 1080)), Is.EqualTo(new Point(960, 540)));
                Assert.That(VncClientForm.GetScreenLocation(new Point(3, 4), Size.Empty, new Size(1920, 1080)), Is.EqualTo(new Point(3, 4)));
            }
        }

        [Test]
        public void RemovedGridsLeaveNoGapInTheNumbers()
        {
            using var listView = new ListView();
            foreach (var number in new[] { 1, 3, 4 })
            {
                listView.Items.Add(new ListViewItem(number.ToString()) { Tag = new SequenceGrid { Number = number } });
            }

            BaseView.RenumberItems(listView);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(listView.Items.Cast<ListViewItem>().Select(item => item.Text), Is.EqualTo(new[] { "1", "2", "3" }));
                Assert.That(listView.Items.Cast<ListViewItem>().Select(item => ((SequenceGrid)item.Tag).Number), Is.EqualTo(new[] { 1, 2, 3 }));
            }
        }

        [Test]
        public void CamerasWithTheSameNameKeepTheirOwnRecorderIndex()
        {
            using var servers = new ComboBox();
            using var camerasToView = new ListView();
            var cameraRepository = Substitute.For<ICameraRepository>();
            var view = Substitute.For<IAddCamerasView>();
            view.VideoServers.Returns(servers);
            view.CamerasToView.Returns(camerasToView);
            view.GetSelectedItem<VideoServer>(servers).Returns(new VideoServer { Id = 1 });
            view.GetItems(camerasToView).Returns(camerasToView.Items);
            camerasToView.Items.Add(new ListViewItem("Camera") { Tag = new VideoServerCamera { Index = 0, Name = "Camera", Guid = "a" } });
            camerasToView.Items.Add(new ListViewItem("Camera") { Tag = new VideoServerCamera { Index = 4, Name = "Camera", Guid = "b" } });
            var presenter = new AddCamerasPresenter(new AddCamerasPresenterDependencies(generalOptionsRepository, cameraRepository,
                Substitute.For<IVideoServerRepository>(), Substitute.For<IVideoSourceRepository>(), Substitute.For<ILogger<AddCameras>>()));
            presenter.SetView(view);

            presenter.SaveCameras();

            var indexes = cameraRepository.ReceivedCalls().SelectMany(call => call.GetArguments()).OfType<Camera>().ToDictionary(camera => camera.Guid, camera => camera.RecorderIndex);
            Assert.That(indexes, Is.EquivalentTo(new Dictionary<string, int> { ["a"] = 0, ["b"] = 4 }));
        }

        [Test]
        public void EveryOperationCanBeSelectedWhenTheParentGroupHasOnlyAFew()
        {
            using var available = new ListView();
            var view = Substitute.For<IAddGroupView>();
            view.LvAvailableOperationsAndCameras.Returns(available);
            var presenter = CreateAddGroupPresenter(view, Substitute.For<IUserEventRepository>());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(presenter.SelectAllOperations, Throws.Nothing);
                Assert.That(presenter.SelectAllCameras, Throws.Nothing);
            }
        }

        [Test]
        public void AnExistingEventIsNotCreatedAgainAndAnUnknownOneIsNotModifiedSilently()
        {
            var view = Substitute.For<IAddGroupView>();
            var userEventRepository = Substitute.For<IUserEventRepository>();
            userEventRepository.GetByName("Existing").Returns(new UserEvent { Id = 2, Name = "Existing" });
            userEventRepository.GetByName("Unknown").Returns((UserEvent)null);
            var presenter = CreateAddGroupPresenter(view, userEventRepository);

            view.GetUserEvent().Returns(new UserEvent { Name = "Existing" });
            presenter.CreateEvent();
            view.Received(1).ShowError(Arg.Any<string>(), Arg.Any<string>());

            view.GetUserEvent().Returns(new UserEvent { Name = "Unknown" });
            presenter.ModifyEvent();
            view.Received(2).ShowError(Arg.Any<string>(), Arg.Any<string>());

            userEventRepository.DidNotReceive().Insert(Arg.Any<UserEvent>());
            userEventRepository.DidNotReceive().Update(Arg.Any<UserEvent>());
        }

        [Test]
        [Apartment(System.Threading.ApartmentState.STA)]
        public void AnAddedCameraGetsAmongTheOtherCamerasOfTheGroup()
        {
            using var serviceProvider = new ServiceCollection().AddSingleton(new PermissionManager<User>()).BuildServiceProvider();
            using var form = new AddGroup(serviceProvider, new Group { Id = 1, Name = "Parent" }, new Group { Id = 3, Name = "Group" });
            var old = new Camera { Id = 1, CameraName = "Old" };
            var added = new Camera { Id = 2, CameraName = "New" };
            var cameraRepository = Substitute.For<ICameraRepository>();
            cameraRepository.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<Camera>(new[] { old, added }));
            cameraRepository.SelectGroupCameras(3, 1).Returns(new System.Collections.ObjectModel.ReadOnlyCollection<Camera>(new[] { old }));
            var operationRepository = Substitute.For<IOperationRepository>();
            operationRepository.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<Operation>(Array.Empty<Operation>()));
            operationRepository.SelectGroupOperations(3, 1).Returns(new System.Collections.ObjectModel.ReadOnlyCollection<Operation>(Array.Empty<Operation>()));
            var presenter = new AddGroupPresenter(new AddGroupPresenterDependencies(generalOptionsRepository, Substitute.For<IGroupRepository>(), Substitute.For<IUserEventRepository>(),
                operationRepository, cameraRepository, Substitute.For<IPermissionRepository>(), Substitute.For<ICameraPermissionRepository>(), new PermissionManager<User>(), Substitute.For<ILogger<AddGroup>>()));
            presenter.SetView(form);

            presenter.LoadForEvent(1);
            presenter.AddAllOperationsAndCameras();

            var items = form.LvOperationsAndCameras.Items.Cast<ListViewItem>().ToList();
            Assert.That(items.Select(item => ((Camera)item.Tag).Id), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(items[1].Group, Is.SameAs(items[0].Group));
        }

        [Test]
        public void SavedPermissionsAreUsedAtOnce()
        {
            using var selected = new ListView();
            var view = Substitute.For<IAddGroupView>();
            view.LvOperationsAndCameras.Returns(selected);
            view.ParentGroup.Returns(new Group { Id = 1, Name = "Parent" });
            view.GetGroup().Returns(new Group { Id = 3, Name = "Group" });
            view.GetUserEvent().Returns(new UserEvent { Name = "Existing" });
            var userEventRepository = Substitute.For<IUserEventRepository>();
            userEventRepository.GetByName("Existing").Returns(new UserEvent { Id = 2, Name = "Existing" });
            var changes = 0;
            void Count(object sender, EventArgs e) => changes++;
            Globals.CameraAccessChanged += Count;
            try
            {
                CreateAddGroupPresenter(view, userEventRepository).SavePermissions();
            }
            finally
            {
                Globals.CameraAccessChanged -= Count;
            }

            Assert.That(changes, Is.EqualTo(1));
        }

        [TestCase(0)]
        [TestCase(3)]
        public void AUserIsNotSavedWithoutThePermissionForIt(int userId)
        {
            var userRepository = Substitute.For<IUserRepository>();
            var permissionManager = new PermissionManager<User>();
            permissionManager.Login(new Mtf.Permissions.Models.User<User> { Tag = new User { Id = 1 } });
            var view = Substitute.For<IAddUserView>();
            view.GetUser().Returns(new User { Id = userId });
            var presenter = new AddUserPresenter(new AddUserPresenterDependencies(generalOptionsRepository, permissionManager, userRepository,
                Substitute.For<IGroupMembersRepository>(), Substitute.For<ILogger<AddUser>>()));
            presenter.SetView(view);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(() => presenter.CreateUserInGroup(new Group { Id = 2, Name = "Group" }), Throws.TypeOf<UnauthorizedAccessException>());
                Assert.That(userRepository.ReceivedCalls(), Is.Empty);
            }
        }

        [Test]
        public void AModifiedDatabaseServerKeepsItsPortAndItsCredentials()
        {
            using var serviceProvider = new ServiceCollection().AddSingleton(new PermissionManager<User>()).BuildServiceProvider();
            var server = new DatabaseServer { Id = 1, Hostname = "server", IpAddress = "10.0.0.1", DbName = "db", DbPort = 14330, DatabaseServerCredentialsId = 9, EncryptedPassword = "kept" };
            using var form = new AddDatabaseServer(serviceProvider, server);

            form.LoadData(server);
            var saved = form.GetDatabaseServerDto().ToModel();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(saved.DbPort, Is.EqualTo(14330));
                Assert.That(saved.DatabaseServerCredentialsId, Is.EqualTo(9));
                Assert.That(saved.EncryptedPassword, Is.EqualTo("kept"));
                Assert.That(saved.DbName, Is.EqualTo("db"));
            }
        }

        private AddGroupPresenter CreateAddGroupPresenter(IAddGroupView view, IUserEventRepository userEventRepository)
        {
            var presenter = new AddGroupPresenter(new AddGroupPresenterDependencies(generalOptionsRepository, Substitute.For<IGroupRepository>(), userEventRepository,
                Substitute.For<IOperationRepository>(), Substitute.For<ICameraRepository>(), Substitute.For<IPermissionRepository>(), Substitute.For<ICameraPermissionRepository>(),
                new PermissionManager<User>(), Substitute.For<ILogger<AddGroup>>()));
            presenter.SetView(view);
            return presenter;
        }
    }
}
