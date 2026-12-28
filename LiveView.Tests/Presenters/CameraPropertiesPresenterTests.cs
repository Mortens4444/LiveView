using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Core.Enums;
using LiveView.Dto;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Presenters;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Mtf.Controls;
using Mtf.Permissions.Services;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LiveView.Tests.Presenters
{
    /// <summary>The camera properties and the URL finder, on views with real controls but without windows.</summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class CameraPropertiesPresenterTests
    {
        private readonly List<IDisposable> controls = new List<IDisposable>();
        private readonly List<CameraFunction> added = new List<CameraFunction>();
        private IGeneralOptionsRepository generalOptionsRepository;
        private ICameraRepository cameraRepository;
        private ICameraFunctionRepository cameraFunctionRepository;

        [SetUp]
        public void SetUp()
        {
            added.Clear();
            generalOptionsRepository = Substitute.For<IGeneralOptionsRepository>();
            generalOptionsRepository.SelectAll().Returns(new ReadOnlyCollection<GeneralOption>(new List<GeneralOption>()));
            cameraRepository = Substitute.For<ICameraRepository>();
            cameraFunctionRepository = Substitute.For<ICameraFunctionRepository>();
            cameraFunctionRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<CameraFunction>(new[]
            {
                new CameraFunction { Id = 1, CameraId = 5, FunctionId = CameraFunctionType.PTZ_Up, FunctionCallback = "http://own/up" }
            }));
            cameraFunctionRepository.InsertAndReturnId<int>(Arg.Do<CameraFunction>(added.Add)).Returns(_ => 100 + added.Count);
        }

        [TearDown]
        public void TearDown()
        {
            controls.ForEach(control => control.Dispose());
            controls.Clear();
        }

        [TestCase(" Maginon ", "Maginon")]
        [TestCase("My own brand", "My own brand")]
        [TestCase("", null)]
        public void TheManufacturerIsStoredWithTheCamera(string text, string expected)
        {
            var view = CreateView(new Camera { Id = 5, CameraName = "Camera", Manufacturer = "Foscam", FullscreenMode = CameraMode.Vlc }, out var presenter);
            presenter.Load();
            Assert.That(view.CbManufacturer.Text, Is.EqualTo("Foscam"));
            Assert.That(view.CbManufacturer.Items, Does.Contain("Maginon"));

            view.CbManufacturer.Text = text;
            presenter.Save();

            cameraRepository.Received(1).Update(Arg.Is<Camera>(camera => camera.Manufacturer == expected));
        }

        [TestCase("rtsp://{username}:{password}@{ip_address}/stream", false, "rtsp://{username}:{password}@192.0.2.1/stream")]
        [TestCase("rtsp://{username}:{password}@{ip_address}/stream", true, "rtsp://operator:p%40ss@192.0.2.1/stream")]
        [TestCase("http://192.0.2.7/video.cgi", true, "http://192.0.2.7/video.cgi")]
        [TestCase("", false, null)]
        public void TheCodeOfTheStreamUrlHoldsThePasswordOnlyOnRequest(string url, bool withCredentials, string expected)
        {
            var view = CreateView(new Camera { Id = 5 }, out var presenter);
            view.TbStreamUrl.Text = url;
            view.TbCameraIpAddress.Text = "192.0.2.1";
            view.TbCameraUsername.Text = "operator";
            view.TbCameraPassword.Password = "p@ss";
            view.ChkCredentialsInCode.Checked = withCredentials;

            presenter.CreateQuickResponseCode();

            Assert.That(ReadCode(view.PbStreamUrl.Image), Is.EqualTo(expected));
        }

        private static string ReadCode(Image image)
        {
            if (image == null)
            {
                return null;
            }

            using (var bitmap = new Bitmap(image))
            {
                var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var pixels = new byte[data.Stride * data.Height];
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
                bitmap.UnlockBits(data);
                return new ZXing.BarcodeReaderGeneric().Decode(pixels, bitmap.Width, bitmap.Height, ZXing.RGBLuminanceSource.BitmapFormat.BGRA32)?.Text;
            }
        }

        [Test]
        public void TheFoundUrlGetsIntoTheFormWithItsMode()
        {
            var view = CreateView(new Camera { Id = 5, CameraName = "Camera", FullscreenMode = CameraMode.Vlc }, out var presenter);
            presenter.Load();

            presenter.SetFoundCamera(new NetCamera { IpAddress = "10.0.0.5", Username = "me", Password = "secret", Manufacturer = "Maginon", StreamUrl = "http://{ip_address}/video", Mode = CameraMode.MortoGraphy });
            presenter.Save();

            cameraRepository.Received(1).Update(Arg.Is<Camera>(camera => camera.IpAddress == "10.0.0.5" && camera.Username == "me"
                && CameraPasswordCryptor.PasswordDecrypt(camera.EncryptedPassword) == "secret" && camera.Manufacturer == "Maginon"
                && camera.StreamUrl == "http://{ip_address}/video" && camera.FullscreenMode == CameraMode.MortoGraphy));
        }

        [Test]
        public void OnlyTheMissingCommandsAreAdded()
        {
            var view = CreateView(new Camera { Id = 5, CameraName = "Camera", FullscreenMode = CameraMode.Vlc }, out var presenter);
            presenter.Load();
            var commandSet = CameraCommandSet.GetAll().Single(item => item.Name == "Netwave");

            presenter.AddCameraFunctions(commandSet);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(added, Has.Count.EqualTo(commandSet.Commands.Count - 1));
                Assert.That(added.Select(cameraFunction => cameraFunction.FunctionId), Has.No.Member(CameraFunctionType.PTZ_Up));
                Assert.That(added.Select(cameraFunction => cameraFunction.CameraId), Is.All.EqualTo(5));
                Assert.That(added.Single(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Load_Preset_2).FunctionCallback,
                    Is.EqualTo("http://{ip_address}/decoder_control.cgi?command=33&user={username}&pwd={password}"));
                Assert.That(view.LvCameraFunctions.Items, Has.Count.EqualTo(commandSet.Commands.Count));
                Assert.That(view.LvCameraFunctions.Items.Cast<ListViewItem>().Select(item => ((CameraFunction)item.Tag).Id), Is.All.Positive, "they can be run and deleted at once");
            }
            cameraFunctionRepository.DidNotReceive().Update(Arg.Any<CameraFunction>());
        }

        [TestCase(CameraUrlAnswer.Mjpeg, CameraMode.Vlc, CameraMode.MortoGraphy)]
        [TestCase(CameraUrlAnswer.Stream, CameraMode.Vlc, CameraMode.Vlc)]
        [TestCase(CameraUrlAnswer.Stream, CameraMode.AxVideoPlayer, CameraMode.FFMpeg)]
        [TestCase(CameraUrlAnswer.Image, CameraMode.Vlc, null)]
        public void TheFinderGivesTheUrlTheManufacturerAndTheModeToTheCamera(CameraUrlAnswer answer, CameraMode actual, CameraMode? expected)
        {
            var camera = new NetCamera { IpAddress = "10.0.0.5", Username = "me", Password = "secret", Manufacturer = "Maginon", Mode = actual };
            var view = CreateFinderView(out var presenter);
            presenter.GetAllManufacturers();
            presenter.SetCamera(camera);
            presenter.GetCamerasByManufacturer();
            Assert.That((view.CbIpAddress.Text, view.TbUsername.Text, view.TbPassword.Text, view.CbManufacturer.SelectedItem), Is.EqualTo(("10.0.0.5", "me", "secret", (object)"Maginon")));

            var index = view.CbCameraUrls.Items.IndexOf("http://[IP_ADDRESS]/videostream.cgi?user=[USERNAME]&pwd=[PASSWORD]");
            presenter.ShowResult(index, answer);
            Assert.That(presenter.UseUrl(camera), Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(camera.StreamUrl, Is.EqualTo("http://{ip_address}/videostream.cgi?user={username}&pwd={password}"));
                Assert.That(camera.Manufacturer, Is.EqualTo("Maginon"));
                Assert.That(camera.Mode, Is.EqualTo(expected));
            }
            view.Received(1).ShowInfo(Arg.Any<string>(), Arg.Is<string>(message => !message.Contains("secret")));
        }

        [Test]
        public void TheFinderTellsWhyItFoundNothing()
        {
            var view = CreateFinderView(out var presenter);
            var messages = new List<string>();
            view.ShowError(Arg.Any<string>(), Arg.Do<string>(messages.Add));

            presenter.ShowResult(-1, CameraUrlAnswer.Unauthorized);
            presenter.ShowResult(-1, CameraUrlAnswer.NoAnswer);
            presenter.ShowResult(-1, CameraUrlAnswer.NoPicture);

            Assert.That(messages, Is.Unique.And.Count.EqualTo(3));
            Assert.That(presenter.UseUrl(new NetCamera()), Is.False, "no URL is selected");
        }

        private ICameraPropertiesView CreateView(Camera camera, out CameraPropertiesPresenter presenter)
        {
            var view = Substitute.For<ICameraPropertiesView>();
            view.Camera.Returns(camera);
            foreach (var property in typeof(ICameraPropertiesView).GetProperties().Where(property => typeof(Control).IsAssignableFrom(property.PropertyType)))
            {
                var control = (Control)Activator.CreateInstance(property.PropertyType);
                controls.Add(control);
                property.GetValue(view).Returns(control);
            }
            view.When(item => item.AddItems(Arg.Any<ComboBox>(), Arg.Any<IEnumerable<string>>())).Do(call => call.Arg<ComboBox>().Items.AddRange(call.Arg<IEnumerable<string>>().ToArray<object>()));

            var videoSourceRepository = Substitute.For<IVideoSourceRepository>();
            videoSourceRepository.SelectAll().Returns(new ReadOnlyCollection<VideoSource>(new List<VideoSource>()));
            presenter = new CameraPropertiesPresenter(new CameraPropertiesPresenterDependencies(null, new PermissionManager<User>(), cameraFunctionRepository, generalOptionsRepository,
                cameraRepository, Substitute.For<IAgentRepository>(), videoSourceRepository, Substitute.For<ILogger<CameraProperties>>()));
            presenter.SetView(view);
            return view;
        }

        private ISearchCameraUrlView CreateFinderView(out SearchCameraUrlPresenter presenter)
        {
            var view = Substitute.For<ISearchCameraUrlView>();
            foreach (var property in typeof(ISearchCameraUrlView).GetProperties().Where(property => typeof(Control).IsAssignableFrom(property.PropertyType)))
            {
                var control = (Control)Activator.CreateInstance(property.PropertyType);
                controls.Add(control);
                property.GetValue(view).Returns(control);
            }

            var permissionManager = new PermissionManager<User>();
            permissionManager.Login(new Mtf.Permissions.Models.User<User> { Tag = new User { Id = 1 } });
            presenter = new SearchCameraUrlPresenter(new SearchCameraUrlDependencies(permissionManager, generalOptionsRepository, Substitute.For<IUserRepository>(), Substitute.For<ILogger<SearchCameraUrlForm>>()));
            presenter.SetView(view);
            return view;
        }
    }
}
