using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services.PasswordHashers;
using Database.Services;
using LiveView.Core.Interfaces;
using LiveView.Dto;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Models.VideoServer;
using LiveView.Presenters;
using Microsoft.Extensions.Logging;
using Mtf.Controls;
using Mtf.Controls.Video;
using Mtf.LanguageService;
using Mtf.MessageBoxes.Enums;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace LiveView.Tests.Presenters
{
    /// <summary>The presenters that store cameras and grids, on views with real controls but without windows.</summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class CameraPresenterTests
    {
        private const int VideoSourceId = 77;

        private readonly List<IDisposable> controls = new List<IDisposable>();
        private readonly List<Grid> grids = new List<Grid>();
        private readonly List<GridCamera> gridCameras = new List<GridCamera>();
        private readonly List<Database.Models.Sequence> sequences = new List<Database.Models.Sequence>();
        private readonly List<SequenceGrid> sequenceGrids = new List<SequenceGrid>();
        private IGeneralOptionsRepository generalOptionsRepository;
        private ICameraRepository cameraRepository;
        private IGridRepository gridRepository;
        private IGridCameraRepository gridCameraRepository;
        private ISequenceRepository sequenceRepository;
        private ISequenceGridsRepository sequenceGridsRepository;
        private IVideoSourceRepository videoSourceRepository;
        private PermissionManager<User> permissionManager;

        [SetUp]
        public void SetUp()
        {
            grids.Clear();
            gridCameras.Clear();
            sequences.Clear();
            sequenceGrids.Clear();

            generalOptionsRepository = Substitute.For<IGeneralOptionsRepository>();
            generalOptionsRepository.SelectAll().Returns(new ReadOnlyCollection<GeneralOption>(new List<GeneralOption>()));
            cameraRepository = Substitute.For<ICameraRepository>();
            cameraRepository.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera>()));
            cameraRepository.SelectCamerasWithSavedData(Arg.Any<IEnumerable<int>>()).Returns(new ReadOnlyCollection<Camera>(new List<Camera>()));
            gridRepository = Substitute.For<IGridRepository>();
            gridRepository.InsertAndReturnId<int>(Arg.Do<Grid>(grids.Add)).Returns(_ => 100 + grids.Count);
            gridCameraRepository = Substitute.For<IGridCameraRepository>();
            gridCameraRepository.When(repository => repository.Insert(Arg.Any<GridCamera>())).Do(call => gridCameras.Add(call.Arg<GridCamera>()));
            sequenceRepository = Substitute.For<ISequenceRepository>();
            sequenceRepository.InsertAndReturnId<int>(Arg.Do<Database.Models.Sequence>(sequences.Add)).Returns(_ => sequences.Count);
            sequenceGridsRepository = Substitute.For<ISequenceGridsRepository>();
            sequenceGridsRepository.When(repository => repository.Insert(Arg.Any<SequenceGrid>())).Do(call => sequenceGrids.Add(call.Arg<SequenceGrid>()));
            permissionManager = new PermissionManager<User>();
            videoSourceRepository = Substitute.For<IVideoSourceRepository>();
            videoSourceRepository.SelectVideoSourceAndAgentInfoByName(Arg.Any<string>(), Arg.Any<string>()).Returns(new Tuple<Database.Models.Agent, VideoSource>(null, null));
            videoSourceRepository.SelectVideoSourceAndAgentInfoByName("10.0.0.1", "webcam").Returns(new Tuple<Database.Models.Agent, VideoSource>(new Database.Models.Agent(), new VideoSource { Id = VideoSourceId }));
        }

        [TearDown]
        public void TearDown()
        {
            controls.ForEach(control => control.Dispose());
            controls.Clear();
        }

        [Test]
        public void SavingTheCamerasOfAServerKeepsTheOnesThatAreStillInTheList()
        {
            var view = CreateAddCamerasView(out var presenter);
            view.CamerasToView.Items.Add(new ListViewItem("New") { Tag = new VideoServerCamera { Index = 1, Name = "New", Guid = "new" } });

            presenter.SaveCameras();

            cameraRepository.DidNotReceive().Delete(Arg.Any<int>());
            cameraRepository.DidNotReceive().DeleteCamerasOfVideoServer(Arg.Any<long>());
            cameraRepository.Received(1).Insert(Arg.Is<Camera>(camera => camera.Guid == "new" && camera.VideoServerId == 5 && camera.RecorderIndex == 1));
            cameraRepository.ReceivedWithAnyArgs(1).Insert(default(Camera));
            view.Received(1).Close();
        }

        [Test]
        public void CameraRemovedFromTheListIsDeletedAfterConfirmation()
        {
            var view = CreateAddCamerasView(out var presenter);
            view.CamerasToView.Items.RemoveAt(0);

            view.ShowConfirm(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Decide>()).Returns(false);
            presenter.SaveCameras();
            cameraRepository.DidNotReceive().Delete(Arg.Any<int>());
            view.DidNotReceive().Close();

            view.ShowConfirm(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Decide>()).Returns(true);
            presenter.SaveCameras();
            cameraRepository.Received(1).Delete(11);
            cameraRepository.ReceivedWithAnyArgs(1).Delete(default(int));
            view.Received(1).Close();
        }

        [Test]
        public void CameraWithSavedImagesIsNotDeletedAndTheReasonIsShown()
        {
            var view = CreateAddCamerasView(out var presenter);
            view.CamerasToView.Items.RemoveAt(0);
            view.ShowConfirm(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<Decide>()).Returns(true);
            cameraRepository.SelectCamerasWithSavedData(Arg.Is<IEnumerable<int>>(ids => ids.Single() == 11)).Returns(new ReadOnlyCollection<Camera>(new[] { new Camera { Id = 11, CameraName = "First" } }));

            presenter.SaveCameras();

            view.Received(1).ShowError(Arg.Any<string>(), Arg.Is<string>(message => message.Contains("saved images") && message.EndsWith("First", StringComparison.Ordinal)));
            cameraRepository.DidNotReceive().Delete(Arg.Any<int>());
            view.DidNotReceive().Close();
        }

        [Test]
        public void TheVideoSourcesOfTheAgentsAreOfferedAsCameras()
        {
            var view = CreateAddCamerasView(out var presenter);
            cameraRepository.SelectAll().Returns(new ReadOnlyCollection<Camera>(new[]
            {
                new Camera { Id = 12, VideoServerId = 5, StreamUrl = "10.0.0.1|on this server" },
                new Camera { Id = 13, VideoServerId = 6, StreamUrl = "10.0.0.1|on another server" }
            }));
            var videoSources = new[] { "webcam", "on this server", "on another server" }.Select(name => new VideoSourceDto { Name = name, EndPoint = "10.0.0.1:1000" });

            presenter.ShowOfferedCameras(new List<VideoServerCamera> { new VideoServerCamera { Name = "Server camera", Guid = "server" } }, presenter.GetCamerasOutsideOfTheServer(new VideoServer { Id = 5 }, videoSources, Array.Empty<AgentInfo>()));

            var offered = view.ServerCameras.Items.Cast<ListViewItem>().ToList();
            Assert.That(offered.Select(item => item.Text), Is.EqualTo(new[] { "Server camera", "10.0.0.1 - webcam", "10.0.0.1 - on this server", Lng.Elem("Other camera (its properties have to be set)") }));
            Assert.That(((Camera)offered[2].Tag).Id, Is.EqualTo(12), "It is the stored camera, not a new one.");

            presenter.AddAllCamera();
            var added = view.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(IAddCamerasView.AddToItems)).GetArguments().OfType<ListViewItem[]>().Single();
            Assert.That(added.Select(item => item.Text), Is.EqualTo(offered.Take(3).Select(item => item.Text)), "The other camera is added only when it is selected.");

            view.CamerasToView.Items.Add((ListViewItem)offered[1].Clone());
            view.CamerasToView.Items.Add((ListViewItem)offered[3].Clone());
            presenter.SaveCameras();

            var inserted = cameraRepository.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ICameraRepository.Insert)).Select(call => (Camera)call.GetArguments()[0]).ToList();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(inserted, Has.Count.EqualTo(2));
                Assert.That(inserted.Select(camera => camera.VideoServerId), Is.All.EqualTo(5));
                Assert.That(inserted.Select(camera => camera.RecorderIndex), Is.All.EqualTo(-1));
                Assert.That((inserted[0].CameraName, inserted[0].FullscreenMode, inserted[0].VideoSourceId, inserted[0].StreamUrl), Is.EqualTo(("webcam", CameraMode.VideoSource, (long?)VideoSourceId, "10.0.0.1|webcam")));
                Assert.That((inserted[1].CameraName, inserted[1].FullscreenMode, inserted[1].StreamUrl), Is.EqualTo((Lng.Elem("Camera"), CameraMode.AxVideoPlayer, (string)null)));
            }
        }

        [Test]
        public void TheScreensOfTheAgentsAreOfferedWithTheirAccess()
        {
            CreateAddCamerasView(out var presenter);
            cameraRepository.SelectAll().Returns(new ReadOnlyCollection<Camera>(new[]
            {
                new Camera { Id = 12, VideoServerId = 5, IpAddress = "127.0.0.1", StreamUrl = "http://{username}:{password}@{ip_address}:4447/screen/2" },
                new Camera { Id = 13, VideoServerId = 6, StreamUrl = "http://screen:made%20up@127.0.0.1:4447/screens" }
            }));
            var stored = CameraPasswordCryptor.PasswordEncrypt("made up password");
            generalOptionsRepository.Get(Setting.ScreenCamerasPassword, Arg.Any<string>()).Returns(stored);
            var agents = new[]
            {
                new AgentInfo { HostName = System.Net.Dns.GetHostName(), ScreenAddresses = new[] { "http://127.0.0.1:4447/screen/1", "http://127.0.0.1:4447/screen/2", "http://127.0.0.1:4447/screens", "http://127.0.0.1:4447/program/<name>" } },
                new AgentInfo { HostName = "OTHER", ScreenAddresses = new[] { "http://192.0.2.7:4448/video/t5" } }
            };

            var cameras = presenter.GetCamerasOutsideOfTheServer(new VideoServer { Id = 5 }, Array.Empty<VideoSourceDto>(), agents);

            Assert.That(cameras, Has.Count.EqualTo(4), "with the other camera");
            using (Assert.EnterMultipleScope())
            {
                Assert.That((cameras[0].CameraName, cameras[0].IpAddress, cameras[0].FullscreenMode), Is.EqualTo(($"{System.Net.Dns.GetHostName()} screen 1", "127.0.0.1", CameraMode.MortoGraphy)));
                Assert.That(CameraUrl.Resolve(cameras[0].StreamUrl, cameras[0]), Is.EqualTo("http://screen:made%20up%20password@127.0.0.1:4447/screen/1"));
                Assert.That(cameras[1].Id, Is.EqualTo(12), "the stored camera of this server; the one of the other server is not offered");
                Assert.That((cameras[2].CameraName, cameras[2].Username, cameras[2].EncryptedPassword), Is.EqualTo(("OTHER video t5", "screen", (string)null)));
            }
        }

        [Test]
        public void CameraRemovedAndAddedAgainIsTheSameCamera()
        {
            var view = CreateAddCamerasView(out var presenter);
            view.CamerasToView.Items.RemoveAt(0);
            view.CamerasToView.Items.Add(new ListViewItem("First") { Tag = new VideoServerCamera { Name = "First", Guid = "first" } });

            presenter.SaveCameras();

            cameraRepository.DidNotReceive().Delete(Arg.Any<int>());
            cameraRepository.DidNotReceive().Insert(Arg.Any<Camera>());
        }

        [Test]
        public void WizardCreatesTheGridsThenTheSequences()
        {
            var view = CreateWizardView(4, out var presenter);
            view.CbX.SelectedItem = "2";

            presenter.AutoCreate();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(view.CbX.Items, Is.EqualTo(new[] { "1", "2" }), "4 cameras are 2 grids.");
                Assert.That(grids.Select(grid => grid.Name), Is.EqualTo(new[] { "Camera 1 - Camera 2", "Camera 3 - Camera 4" }));
                Assert.That(grids.Select(grid => (grid.Rows, grid.Columns)), Is.All.EqualTo((1, 2)));
                Assert.That(gridCameras.Select(gridCamera => (gridCamera.GridId, gridCamera.CameraId, gridCamera.InitCol)), Is.EqualTo(new (int, int?, int)[] { (101, 1, 0), (101, 2, 1), (102, 3, 0), (102, 4, 1) }));
                Assert.That(gridCameras.Select(gridCamera => gridCamera.CameraMode), Is.All.EqualTo(CameraMode.Vlc));
                Assert.That(sequences.Select(sequence => sequence.Name), Is.EqualTo(new[] { "Camera 1 - Camera 2 - Camera 3 - Camera 4" }));
                Assert.That(sequenceGrids.Select(sequenceGrid => (sequenceGrid.GridId, sequenceGrid.Number)), Is.EqualTo(new[] { (101, 1), (102, 2) }));
            }
        }

        [TestCase(0)]
        [TestCase(3)]
        public void WizardCreatesNothingWhenTheCamerasDoNotFillTheGrids(int cameraCount)
        {
            var view = CreateWizardView(cameraCount, out var presenter);

            presenter.AutoCreate();

            Assert.That(grids, Is.Empty);
            view.Received(1).ShowError(Arg.Any<string>(), Arg.Any<string>());
        }

        [Test]
        public void WizardStoresTheVideoSourcesOfTheAgents()
        {
            var view = CreateWizardView(1, out var presenter);
            view.RightSide.Items.Add(new ListViewItem { Tag = new VideoSourceDto { Name = "webcam", EndPoint = "10.0.0.1:1000" } });

            presenter.AutoCreate();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(grids.Single().Name, Is.EqualTo("Camera 1 - webcam"));
                Assert.That(gridCameras[1].CameraId, Is.Null);
                Assert.That(gridCameras[1].VideoSourceId, Is.EqualTo(VideoSourceId));
                Assert.That(gridCameras[1].CameraMode, Is.EqualTo(CameraMode.VideoSource));
            }
        }

        [Test]
        public void GridIsSavedWithItsCells()
        {
            var view = CreateAddGridView(out var presenter);
            AddCell(view, new MatrixRegion(0, 0, 1, 2), new CameraDto { Id = 12, CameraName = "Camera", FullscreenMode = CameraMode.Vlc });
            AddCell(view, new MatrixRegion(2, 0), new VideoSourceDto { Name = "webcam", EndPoint = "10.0.0.1:1000" });

            Assert.That(presenter.SaveGrid(), Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(grids, Has.Count.EqualTo(1));
                Assert.That((gridCameras[0].InitRow, gridCameras[0].InitCol, gridCameras[0].EndRow, gridCameras[0].EndCol), Is.EqualTo((0, 0, 1, 2)));
                Assert.That((gridCameras[0].CameraId, gridCameras[0].CameraMode, gridCameras[0].VideoSourceId), Is.EqualTo(((int?)12, CameraMode.Vlc, (int?)null)));
                Assert.That((gridCameras[1].CameraId, gridCameras[1].CameraMode, gridCameras[1].VideoSourceId), Is.EqualTo(((int?)null, CameraMode.VideoSource, (int?)VideoSourceId)));
                Assert.That(gridCameras.Select(gridCamera => gridCamera.GridId), Is.All.EqualTo(101));
            }
        }

        [Test]
        public void GridWithAnUnknownVideoSourceIsNotSaved()
        {
            var view = CreateAddGridView(out var presenter);
            AddCell(view, new MatrixRegion(0, 0), new VideoSourceDto { Name = "unknown", EndPoint = "10.0.0.1:1000" });

            Assert.That(presenter.SaveGrid(), Is.False, "the window stays open");

            Assert.That(grids, Is.Empty);
            view.Received(1).ShowError(Arg.Any<string>(), Arg.Any<string>());
        }

        private IAddCamerasView CreateAddCamerasView(out AddCamerasPresenter presenter)
        {
            var videoServer = new VideoServer { Id = 5 };
            cameraRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<Camera>(new[]
            {
                new Camera { Id = 11, CameraName = "First", Guid = "first", VideoServerId = 5 },
                new Camera { Id = 12, CameraName = "Second", Guid = "second", VideoServerId = 5 }
            }));
            var view = Substitute.For<IAddCamerasView>();
            view.VideoServers.Returns(Create<ComboBox>());
            view.ServerCameras.Returns(Create<ListView>());
            view.ServerCameras.Items.AddRange(new[] { new ListViewItem("First"), new ListViewItem("New") });
            view.CamerasToView.Returns(Create<ListView>());
            view.GetItems(Arg.Any<ListView>()).Returns(call => call.Arg<ListView>().Items);
            view.GetSelectedItem<VideoServer>(Arg.Any<ComboBox>()).Returns(videoServer);
            view.LblServerCameras.Returns(Create<Label>());

            presenter = new AddCamerasPresenter(new AddCamerasPresenterDependencies(generalOptionsRepository, cameraRepository, Substitute.For<IVideoServerRepository>(), videoSourceRepository, Substitute.For<ILogger<AddCameras>>()));
            presenter.SetView(view);
            presenter.LoadStoredCameras(videoServer);
            return view;
        }

        /// <summary>The template grid has 2 cells next to each other.</summary>
        private IAutoCreateWizardView CreateWizardView(int cameraCount, out AutoCreateWizardPresenter presenter)
        {
            gridCameraRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<GridCamera>(new[] { new GridCamera { InitCol = 0 }, new GridCamera { InitCol = 1 } }));
            var view = Substitute.For<IAutoCreateWizardView>();
            view.RightSide.Returns(Create<ListView>());
            view.CbGrids.Returns(Create<ComboBox>());
            view.CbGrids.Items.Add(new Grid { Id = 1, Name = "Template", Rows = 1, Columns = 2 });
            view.CbGrids.SelectedIndex = 0;
            view.CbX.Returns(Create<ComboBox>());
            view.ChkCreateSequences.Returns(Create<CheckBox>());
            view.ChkCreateSequences.Checked = true;
            view.TbGridNamePrefix.Returns(Create<TextBox>());
            view.TbGridNamePostfix.Returns(Create<TextBox>());
            view.TbSequenceNamePrefix.Returns(Create<TextBox>());
            view.TbSequenceNamePostfix.Returns(Create<TextBox>());
            view.NudSecondsToShow.Returns(Create<NumericUpDown>());
            view.PbCheck.Returns(Create<MtfPictureBox>());
            var imageList = new ImageList();
            controls.Add(imageList);
            for (var i = 0; i < 3; i++)
            {
                imageList.Images.Add(new System.Drawing.Bitmap(16, 16));
            }
            view.ImageList.Returns(imageList);
            for (var i = 1; i <= cameraCount; i++)
            {
                view.RightSide.Items.Add(new ListViewItem { Tag = new Camera { Id = i, CameraName = $"Camera {i}", FullscreenMode = CameraMode.Vlc } });
            }

            presenter = new AutoCreateWizardPresenter(new AutoCreateWizardPresenterDependencies(generalOptionsRepository, sequenceRepository, cameraRepository, gridRepository,
                gridCameraRepository, sequenceGridsRepository, videoSourceRepository, Substitute.For<ILogger<AutoCreateWizard>>()));
            presenter.SetView(view);
            presenter.AfterItemCountChange();
            return view;
        }

        [TestCase(CameraMode.MortoGraphy, "http://127.0.0.1:1/stream", true, typeof(MortoGraphyWindow))]
        [TestCase(CameraMode.MortoGraphy, "http://127.0.0.1:1/stream", false, typeof(Label))]
        [TestCase(CameraMode.MortoGraphy, null, true, typeof(Label))]
        [TestCase(CameraMode.AxVideoPlayer, null, true, typeof(Label))]
        [TestCase(CameraMode.SunellCamera, null, true, typeof(Label))]
        [TestCase(CameraMode.VideoSource, "10.0.0.9|webcam", true, typeof(Label))]
        public void TheLivePictureOfACellIsBelowTheSettingsOfTheGrid(CameraMode mode, string streamUrl, bool permitted, Type expected)
        {
            const int cameraId = 987654; // No recorder serves it.
            var camera = new Camera { Id = cameraId, CameraName = "Camera", FullscreenMode = mode, StreamUrl = streamUrl, PermissionCamera = 1 };
            cameraRepository.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera> { camera }));
            LogIn(permitted);
            var view = CreateAddGridView(out var presenter);
            var settings = Create<Panel>();
            view.PMain.Controls.Add(settings);
            view.NudNumberOfRows.Value = 1;
            view.NudNumberOfColumns.Value = 1;
            AddCell(view, new MatrixRegion(0, 0), CameraDto.FromModel(camera));
            var count = view.PMain.Controls.Count;

            presenter.ConnectToCameraChanged();
            Assert.That(view.PMain.Controls, Has.Count.EqualTo(count), "it is turned off");

            view.ChkConnectToCamera.Checked = true;
            presenter.ConnectToCameraChanged();
            var picture = view.PMain.Controls[view.PMain.Controls.Count - 1];
            using (Assert.EnterMultipleScope())
            {
                Assert.That(view.PMain.Controls, Has.Count.EqualTo(count + 1));
                Assert.That(picture, Is.TypeOf(expected));
                Assert.That(view.PMain.Controls.GetChildIndex(settings), Is.LessThan(view.PMain.Controls.GetChildIndex(picture)), "the first control is on the top");
            }

            view.ChkConnectToCamera.Checked = false;
            presenter.ConnectToCameraChanged();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(view.PMain.Controls, Has.Count.EqualTo(count));
                Assert.That(picture.IsDisposed, Is.True);
            }
        }

        private void LogIn(bool mayViewCameras)
        {
            permissionManager.Login(new Mtf.Permissions.Models.User<User>
            {
                Username = "test",
                Tag = new User(),
                IndividualPermissions = new List<Mtf.Permissions.Models.Permission>
                {
                    new Mtf.Permissions.Models.Permission { PermissionGroup = typeof(CameraGroupPermissions_001_060), PermissionValue = (long)CameraGroupPermissions_001_060.Camera_001, IsAllowed = mayViewCameras }
                }
            });
        }

        private IAddGridView CreateAddGridView(out AddGridPresenter presenter)
        {
            var view = Substitute.For<IAddGridView>();
            var window = Create<Panel>();
            window.Controls.Add(Create<Panel>());
            view.Controls.Returns(window.Controls);
            view.TbGridName.Returns(Create<TextBox>());
            view.NudPixelsFromBottom.Returns(Create<NumericUpDown>());
            view.NudPixelsFromRight.Returns(Create<NumericUpDown>());
            view.NudNumberOfRows.Returns(Create<NumericUpDown>());
            view.NudNumberOfColumns.Returns(Create<NumericUpDown>());
            view.ChkCreateSequence.Returns(Create<CheckBox>());
            view.ChkConnectToCamera.Returns(Create<CheckBox>());
            view.PMain.Returns((Panel)window.Controls[0]);

            var videoServerRepository = Substitute.For<IVideoServerRepository>();
            videoServerRepository.SelectAll().Returns(new ReadOnlyCollection<VideoServer>(new List<VideoServer>()));
            presenter = new AddGridPresenter(new AddGridPresenterDependencies(Substitute.For<IDisplayManager>(), videoSourceRepository, generalOptionsRepository, gridRepository,
                videoServerRepository, cameraRepository, gridCameraRepository, sequenceRepository, sequenceGridsRepository, permissionManager, Substitute.For<ILogger<AddGrid>>()));
            presenter.SetView(view);
            return view;
        }

        private void AddCell(IAddGridView view, MatrixRegion matrixRegion, object shown)
        {
            var comboBox = Create<ComboBox>();
            comboBox.Tag = matrixRegion;
            comboBox.Items.Add(shown);
            comboBox.SelectedIndex = 0;
            view.Controls[0].Controls.Add(comboBox);
        }

        private T Create<T>() where T : Control, new()
        {
            var control = new T();
            controls.Add(control);
            return control;
        }
    }
}
