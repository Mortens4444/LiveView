using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Repositories.InMemory;
using LiveView.CustomEventArgs;
using LiveView.Dto;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Presenters;
using LiveView.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Controls;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LiveView.Tests.Presenters
{
    /// <summary>Maps with a 3D model: how they are edited, saved and shown.</summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    [NonParallelizable]
    public class MapPresenterTests
    {
        private static readonly byte[] Model = Encoding.ASCII.GetBytes("glTF and the rest of the model");

        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private InMemoryMapRepository mapRepository;
        private InMemoryActionObjectRepository actionObjectRepository;
        private InMemoryMapActionObjectRepository mapActionObjectRepository;
        private IMap3DView map3DView;
        private IMapCreatorView view;
        private IReadOnlyCollection<Map3DObject> shownObjects;
        private byte[] shownModel;

        [SetUp]
        public void SetUp()
        {
            mapRepository = new InMemoryMapRepository();
            actionObjectRepository = new InMemoryActionObjectRepository();
            mapActionObjectRepository = new InMemoryMapActionObjectRepository();
            foreach (var map in mapRepository.SelectAll())
            {
                mapRepository.Delete(map.Id);
            }

            map3DView = Substitute.For<IMap3DView>();
            map3DView.When(x => x.ShowObjects(Arg.Any<IReadOnlyCollection<Map3DObject>>())).Do(call => shownObjects = call.Arg<IReadOnlyCollection<Map3DObject>>());
            map3DView.When(x => x.ShowModel(Arg.Any<byte[]>(), Arg.Any<bool>())).Do(call => shownModel = call.Arg<byte[]>());
        }

        [TearDown]
        public void TearDown()
        {
            disposables.ForEach(disposable => disposable.Dispose());
            disposables.Clear();
        }

        [Test]
        public void AGlbFileIsShownIn3DAndSavedWithItsObjects()
        {
            var presenter = CreatePresenter();
            presenter.LoadMapFile(CreateFile("building.glb", Model));
            Assert.That((map3DView.Visible, shownModel), Is.EqualTo((true, Model)), "chosen automatically");

            presenter.AddObject();
            map3DView.Received().PickPoint(null);
            map3DView.PointPicked += Raise.Event<EventHandler<Map3DPoint>>(map3DView, new Map3DPoint(1, 2, 3));
            var id = shownObjects.Single().Id;
            map3DView.ObjectChanged += Raise.Event<EventHandler<(string, Map3DPoint, Size)>>(map3DView, (id, new Map3DPoint(4, 5, 6), new Size(200, 150)));
            view.CbMap.Text = "Building";
            Assert.That(presenter.SaveMap(), Is.True);

            var map = mapRepository.SelectAll().Single();
            var mapObject = actionObjectRepository.SelectWhere(new { map.Id }).Single();
            using (Assert.EnterMultipleScope())
            {
                Assert.That((map.Name, map.HasModel, map.MapImage), Is.EqualTo(("Building", true, (byte[])null)));
                Assert.That(mapRepository.SelectModel(map.Id), Is.EqualTo(Model));
                Assert.That((mapObject.PositionX, mapObject.PositionY, mapObject.PositionZ, mapObject.Width, mapObject.Height), Is.EqualTo(((double?)4, (double?)5, (double?)6, 200, 150)));
            }

            // The saved map is opened and saved again: nothing is added and nothing is lost.
            presenter.Load();
            Assert.That((map3DView.Visible, shownModel, shownObjects.Single().Position), Is.EqualTo((true, Model, new Map3DPoint(4, 5, 6))));
            Assert.That(presenter.SaveMap(), Is.True);
            Assert.That(actionObjectRepository.SelectWhere(new { map.Id }).Single().PositionX, Is.EqualTo(4));
            Assert.That(mapRepository.SelectModel(map.Id), Is.EqualTo(Model));
        }

        [Test]
        public void ThePictureAndTheModelOfABuildingAreTwoMaps()
        {
            var presenter = CreatePresenter();
            presenter.LoadMapFile(CreatePicture());
            presenter.AddObject();
            view.CbMap.Text = "Building";
            Assert.That(presenter.SaveMap(), Is.True);
            presenter.Load();

            presenter.LoadMapFile(CreateFile("building.GLB", Model));
            Assert.That((map3DView.Visible, view.PCanvas.BackgroundImage, view.CbMap.Text), Is.EqualTo((true, (Image)null, "")), "a new map");
            Assert.That(presenter.SaveMap(), Is.False, "it has no name yet");
            map3DView.PointPicked += Raise.Event<EventHandler<Map3DPoint>>(map3DView, new Map3DPoint(1, 2, 3));
            view.CbMap.Text = "Building 3D";
            Assert.That(presenter.SaveMap(), Is.True);

            var maps = mapRepository.SelectAll().OrderBy(map => map.Name).ToList();
            Assert.That(maps.Select(map => (map.Name, map.HasModel, map.MapImage != null)), Is.EqualTo(new[] { ("Building", false, true), ("Building 3D", true, false) }));
            Assert.That(maps.Select(map => actionObjectRepository.SelectWhere(new { map.Id }).Single().PositionX), Is.EqualTo(new double?[] { null, 1 }));

            // The other way round too.
            view.CbMap.SelectedIndex = -1;
            presenter.Load();
            view.CbMap.SelectedItem = view.CbMap.Items.Cast<Map>().Single(map => map.HasModel);
            Assert.That(map3DView.Visible, Is.True);
            presenter.LoadMapFile(CreatePicture());
            Assert.That((map3DView.Visible, view.CbMap.SelectedItem, view.PCanvas.BackgroundImage != null), Is.EqualTo((false, (object)null, true)));
        }

        [Test]
        public void AnotherModelReplacesTheModelOfTheMap()
        {
            var presenter = CreatePresenter();
            presenter.LoadMapFile(CreateFile("building.glb", Model));
            map3DView.PointPicked += Raise.Event<EventHandler<Map3DPoint>>(map3DView, new Map3DPoint(1, 2, 3));
            view.CbMap.Text = "Building";
            Assert.That(presenter.SaveMap(), Is.True);
            presenter.Load();

            var other = Encoding.ASCII.GetBytes("glTF and the rest of another model");
            presenter.LoadMapFile(CreateFile("other.glb", other));
            Assert.That(presenter.SaveMap(), Is.True);

            var map = mapRepository.SelectAll().Single();
            Assert.That(mapRepository.SelectModel(map.Id), Is.EqualTo(other));
            Assert.That(actionObjectRepository.SelectWhere(new { map.Id }), Is.Empty, "the objects of the old model");
        }

        [Test]
        public void AFileThatIsNotGlbIsRefused()
        {
            var presenter = CreatePresenter();
            presenter.LoadMapFile(CreateFile("text.glb", Encoding.ASCII.GetBytes("{ \"asset\": {} }")));

            view.Received().ShowError(Arg.Any<string>(), Arg.Any<string>());
            Assert.That((map3DView.Visible, shownModel), Is.EqualTo((false, (byte[])null)));
        }

        [Test]
        public void TheObjectsOfTheModelCanBeClickedInTheMainWindow()
        {
            var camera = new Camera { Id = 8, CameraName = "gate" };
            var cameraRepository = Substitute.For<ICameraRepository>();
            cameraRepository.Select(8).Returns(camera);
            var pictureId = SaveMap("Picture", false, new ActionObject { Comment = "", Width = 10, Height = 10 });
            var modelId = SaveMap("Model", true,
                new ActionObject { Comment = "camera", ActionType = MapActionType.OpenCamera, ActionReferencedId = 8, PositionX = 1, PositionY = 2, PositionZ = 3 },
                new ActionObject { Comment = "map", ActionType = MapActionType.OpenMap, ActionReferencedId = pictureId, PositionX = 0, PositionY = 0, PositionZ = 0 });
            var container = Track(new Panel());
            var loader = new TestMapLoader(container, Track(new ToolTip()), new MapLoaderDependencies(mapRepository, cameraRepository, Substitute.For<IVideoSourceRepository>(),
                Substitute.For<IAgentRepository>(), actionObjectRepository, null), map3DView);
            CameraObjectClickedEventArgs clicked = null;
            loader.CameraObjectClicked += e => clicked = e;

            loader.LoadMap(MapDto.FromModel(mapRepository.Select(modelId), actionObjectRepository));
            Assert.That((map3DView.Visible, shownModel), Is.EqualTo((true, Model)));
            Assert.That(shownObjects.Select(mapObject => mapObject.Comment), Is.EqualTo(new[] { "camera", "map" }));

            Click("camera");
            Assert.That(clicked?.Camera, Is.SameAs(camera));

            Click("map");
            Assert.That((map3DView.Visible, shownModel, container.Controls.Count), Is.EqualTo((false, (byte[])null, 1)));

            void Click(string comment) =>
                map3DView.ObjectClicked += Raise.Event<EventHandler<string>>(map3DView, shownObjects.Single(mapObject => mapObject.Comment == comment).Id);
        }

        [Test]
        public void TheMapIsSeenBehindTheIcons()
        {
            byte[] icon;
            using (var image = new Bitmap(10, 10))
            {
                image.SetPixel(5, 5, Color.Red);
                icon = LiveView.Services.ImageConverter.ImageToByteArray(image, System.Drawing.Imaging.ImageFormat.Png);
            }

            var mapId = SaveMap("Picture", false,
                new ActionObject { Comment = "icon", X = 0, Y = 0, Width = 10, Height = 10, Image = icon },
                new ActionObject { Comment = "camera", X = 15, Y = 0, Width = 10, Height = 10, ActionType = MapActionType.OpenCamera, ActionReferencedId = 8 },
                new ActionObject { Comment = "nothing", X = 30, Y = 0, Width = 10, Height = 10 });
            var container = Track(new MtfPictureBox { Size = new Size(40, 30), SizeMode = PictureBoxSizeMode.Zoom, RepositioningAndResizingControlsOnResize = true });
            var loader = new TestMapLoader(container, Track(new ToolTip()), new MapLoaderDependencies(mapRepository, Substitute.For<ICameraRepository>(),
                Substitute.For<IVideoSourceRepository>(), Substitute.For<IAgentRepository>(), actionObjectRepository, null), map3DView);
            var map = MapDto.FromModel(mapRepository.Select(mapId), actionObjectRepository);
            map.MapImage = Track(new Bitmap(40, 30));
            using (var graphics = Graphics.FromImage(map.MapImage))
            {
                graphics.Clear(Color.Blue);
            }

            loader.LoadMap(map);

            using (var screen = new Bitmap(40, 30))
            {
                container.DrawToBitmap(screen, container.ClientRectangle);
                Assert.That(screen.GetPixel(1, 1).ToArgb(), Is.EqualTo(Color.Blue.ToArgb()), "the transparent part of the icon");
                Assert.That(screen.GetPixel(5, 5).R, Is.GreaterThan(100), "the icon itself");
                Assert.That(screen.GetPixel(15, 0).ToArgb(), Is.EqualTo(Color.Blue.ToArgb()), "around the icon of a camera without an image");
                Assert.That(container.Controls.Cast<Control>().Select(control => control.BackgroundImage != null), Is.EqualTo(new[] { true, true, false }));
                Assert.That(screen.GetPixel(35, 5).ToArgb(), Is.EqualTo(Color.Black.ToArgb()), "an object that could not be seen otherwise");
            }
        }

        [Test]
        public void ThePicturesOfEveryCameraCanBeTurnedOnAndOff()
        {
            var pictures = Substitute.For<MapObjectPictures>(new MapObjectPicturesDependencies(null, null, null, null, null));
            pictures.Open(Arg.Any<MapActionType>(), Arg.Any<int>()).Returns(call =>
                CameraPictureSource.Open(new Camera { Id = 90000 + call.Arg<int>(), CameraName = "none", StreamUrl = "" }, _ => null, NullLogger.Instance));
            var modelId = SaveMap("Model", true, new ActionObject { Comment = "", ActionType = MapActionType.OpenCamera, ActionReferencedId = 8, PositionX = 1, PositionY = 2, PositionZ = 3 });
            var pictureId = SaveMap("Picture", false,
                new ActionObject { Comment = "", Width = 10, Height = 10, ActionType = MapActionType.OpenCamera, ActionReferencedId = 8, ShowPicture = true },
                new ActionObject { Comment = "", Width = 10, Height = 10, ActionType = MapActionType.OpenCamera, ActionReferencedId = 9 },
                new ActionObject { Comment = "", Width = 10, Height = 10, ActionType = MapActionType.GoToPreset, ActionReferencedId = 8 });
            var emptyId = SaveMap("Empty", false, new ActionObject { Comment = "", Width = 10, Height = 10, ActionType = MapActionType.OpenMap, ActionReferencedId = modelId });
            var loader = new TestMapLoader(Track(new Panel()), Track(new ToolTip()), new MapLoaderDependencies(mapRepository, Substitute.For<ICameraRepository>(), Substitute.For<IVideoSourceRepository>(),
                Substitute.For<IAgentRepository>(), actionObjectRepository, pictures), map3DView);
            var states = new List<(bool, bool)>();
            loader.Changed += (sender, e) => states.Add((loader.HasCameras, loader.ShowsEveryPicture));

            Assert.That(Opened(() => Load(pictureId)), Is.EqualTo(1), "as it was set in the map creator");
            Assert.That(states.Last(), Is.EqualTo((true, false)), "one of them is off");
            Assert.That(Opened(loader.ToggleCameraPictures), Is.EqualTo(2), "without the button of the preset");
            Assert.That(states.Last(), Is.EqualTo((true, true)));
            Assert.That(Opened(loader.ToggleCameraPictures), Is.Zero);
            Assert.That(states.Last(), Is.EqualTo((true, false)));
            Assert.That(Opened(loader.ToggleCameraPictures), Is.EqualTo(2));

            Assert.That(Opened(() => Load(modelId)), Is.EqualTo(1));
            Assert.That(shownObjects.Single().Picture, Is.Not.Null);
            Assert.That(Opened(loader.ToggleCameraPictures), Is.Zero);
            Assert.That(shownObjects.Single().Picture, Is.Null);
            Assert.That(Opened(() => Load(pictureId)), Is.Zero, "they stay off on the other map too");

            // The next start of the program.
            loader.ShowEveryPicture = true;
            Assert.That(Opened(() => Load(pictureId)), Is.EqualTo(2));
            Assert.That(states.Last(), Is.EqualTo((true, true)));

            Load(emptyId);
            Assert.That(states.Last().Item1, Is.False);
            loader.Clear();

            void Load(int id) => loader.LoadMap(MapDto.FromModel(mapRepository.Select(id), actionObjectRepository));

            int Opened(Action action)
            {
                pictures.ClearReceivedCalls();
                action();
                return pictures.ReceivedCalls().Count();
            }
        }

        private int SaveMap(string name, bool hasModel, params ActionObject[] mapObjects)
        {
            using (var picture = new Bitmap(40, 30))
            {
                var id = mapRepository.InsertAndReturnId<int>(new Map
                {
                    Name = name,
                    Comment = "",
                    OriginalWidth = 40,
                    OriginalHeight = 30,
                    MapImage = hasModel ? null : LiveView.Services.ImageConverter.ImageToByteArray(picture, System.Drawing.Imaging.ImageFormat.Png)
                });
                mapRepository.UpdateModel(id, hasModel ? Model : null);
                foreach (var mapObject in mapObjects)
                {
                    ((Mtf.Database.Interfaces.IRepository<MapActionObject, int>)mapActionObjectRepository).Insert(new MapActionObject
                    {
                        MapId = id,
                        ActionObjectId = actionObjectRepository.InsertAndReturnId<int>(mapObject)
                    });
                }
                return id;
            }
        }

        private MapCreatorPresenter CreatePresenter()
        {
            var canvas = Track(new Panel { Size = new Size(400, 300) });
            view = Substitute.For<IMapCreatorView>();
            view.PCanvas.Returns(canvas);
            view.PModelObjects.Returns(Track(new Panel()));
            view.PTemplate.Returns(Track(new MovableSizablePanel { Size = new Size(63, 48) }));
            view.CbMap.Returns(Track(new ComboBox()));
            view.RtbComment.Returns(Track(new RichTextBox()));
            view.CmsObjectMenu.Returns(Track(new ContextMenuStrip()));
            view.TsmiOpenCamera.Returns(Track(new ToolStripMenuItem()));
            view.TsmiOpenMap.Returns(Track(new ToolStripMenuItem()));
            view.TsmiGoToPreset.Returns(Track(new ToolStripMenuItem()));
            view.TsmiShowPicture.Returns(Track(new ToolStripMenuItem()));
            view.Map3DView.Returns(map3DView);

            var generalOptionsRepository = Substitute.For<IGeneralOptionsRepository>();
            generalOptionsRepository.SelectAll().Returns(new ReadOnlyCollection<GeneralOption>(new List<GeneralOption>()));
            var permissionManager = new PermissionManager<User>();
            permissionManager.Login(new Mtf.Permissions.Models.User<User>
            {
                Username = "test",
                Tag = new User { Id = 1 },
                IndividualPermissions = new[] { MapManagementPermissions.Create, MapManagementPermissions.Update }
                    .Select(permission => new Mtf.Permissions.Models.Permission { PermissionGroup = typeof(MapManagementPermissions), PermissionValue = (long)permission, IsAllowed = true })
                    .ToList()
            });

            var presenter = new MapCreatorPresenter(new MapCreatorPresenterDependencies(Empty<IAgentRepository>(), Empty<IVideoServerRepository>(), Empty<ICameraRepository>(),
                Empty<ICameraFunctionRepository>(), Empty<IVideoSourceRepository>(), Empty<IGridCameraRepository>(), generalOptionsRepository, mapRepository, actionObjectRepository,
                mapActionObjectRepository, null, permissionManager, NullLogger<LiveView.Forms.MapCreator>.Instance));
            presenter.SetView(view);

            // The form calls these.
            canvas.BackgroundImageChanged += (sender, e) => presenter.SetImageLocationAndSize();
            view.CbMap.SelectedIndexChanged += (sender, e) => presenter.SelectMap();
            presenter.Load();
            return presenter;
        }

        private static TRepository Empty<TRepository>() where TRepository : class
        {
            var repository = Substitute.For<TRepository>();
            switch (repository)
            {
                case IVideoServerRepository videoServers:
                    videoServers.SelectAll().Returns(new ReadOnlyCollection<Database.Models.VideoServer>(new List<Database.Models.VideoServer>()));
                    break;
                case ICameraRepository cameras:
                    cameras.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera>()));
                    break;
                case ICameraFunctionRepository functions:
                    functions.SelectAll().Returns(new ReadOnlyCollection<CameraFunction>(new List<CameraFunction>()));
                    break;
            }
            return repository;
        }

        private T Track<T>(T disposable) where T : IDisposable
        {
            disposables.Add(disposable);
            return disposable;
        }

        private static string CreatePicture()
        {
            var path = CreateFile("map.png", Array.Empty<byte>());
            using (var picture = new Bitmap(40, 30))
            {
                picture.Save(path);
            }
            return path;
        }

        private static string CreateFile(string name, byte[] content)
        {
            var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{Guid.NewGuid():N}-{name}");
            File.WriteAllBytes(path, content);
            return path;
        }

        private sealed class TestMapLoader : MapLoader
        {
            private readonly IMap3DView view;

            public TestMapLoader(Control container, ToolTip toolTip, MapLoaderDependencies dependencies, IMap3DView view) : base(container, toolTip, dependencies)
            {
                this.view = view;
            }

            protected override IMap3DView CreateMap3DView() => view;
        }
    }
}
