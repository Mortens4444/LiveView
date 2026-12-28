using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Dto;
using LiveView.Forms;
using LiveView.Models.Dependencies;
using LiveView.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using Mtf.Police.Database;
using Mtf.Police.Database.Models;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class WantedPersonTests
    {
        private const int CameraSide = 0;
        private const int PersonSide = 1;
        private const string Thumbnail = "https://www.police.hu/sites/default/files/koral_public_thumbnails/12";
        private const string Picture = "https://www.police.hu/sites/default/files/koral_public_images/12";

        private readonly List<Exception> windowErrors = new List<Exception>();

        /// <summary>Without it Windows Forms shows an error of a window in a dialog, and the test waits until somebody closes that.</summary>
        [SetUp]
        public void SetUp()
        {
            windowErrors.Clear();
            Application.ThreadException += Application_ThreadException;
        }

        [TearDown]
        public void TearDown()
        {
            Application.ThreadException -= Application_ThreadException;
            Assert.That(windowErrors, Is.Empty);
        }

        [TestCase("", 3)]
        [TestCase("kovacs", 2)]
        [TestCase("  KOVÁCS  lopás ", 1)]
        [TestCase("lopas", 2)]
        [TestCase("Nagy csalás", 0)]
        public void ThePersonsAreFoundByNameAndCrime(string text, int count)
        {
            var filter = new WantedPersonFilter(new[]
            {
                Person(name: "KOVÁCS TESZT", crime: "LOPÁS - BTK 370.§"),
                Person(name: "KOVÁCS PRÓBA", crime: "CSALÁS"),
                Person(name: "NAGY TESZT", crime: "LOPÁS")
            });

            Assert.That(filter.Find(text), Has.Count.EqualTo(count));
        }

        [Test]
        public void APersonWithoutACrimeIsFoundToo()
        {
            Assert.That(new WantedPersonFilter(new[] { Person(name: "TESZT") }).Find("teszt"), Has.Count.EqualTo(1));
        }

        [TestCase(Thumbnail, Picture, Thumbnail)]
        [TestCase(Picture, Picture)]
        [TestCase("https://www.police.hu/themes/custom/police/images/silhouettes/silhouette_ent_szemely_elfpar.png")]
        [TestCase("https://police.hu.example.com/koral_public_thumbnails/12")]
        [TestCase("https://notpolice.hu/koral_public_thumbnails/12")]
        [TestCase("http://www.police.hu/koral_public_thumbnails/12")]
        [TestCase("file:///C:/koral_public_thumbnails/12")]
        [TestCase("")]
        [TestCase(null)]
        public void OnlyThePicturesOfPoliceHuAreDownloaded(string imageUrl, params string[] expected)
        {
            Assert.That(WantedPersonPictures.GetPictureAddresses(Person(imageUrl: imageUrl)).Select(address => address.AbsoluteUri), Is.EqualTo(expected));
        }

        [TestCase("748151", "https://www.police.hu/hu/koral/elfogatoparancs-alapjan-korozott-szemelyek/748151")]
        [TestCase("../x", null)]
        [TestCase("", null)]
        [TestCase(null, null)]
        public void ThePageOfThePersonIsKnown(string recordId, string expected)
        {
            Assert.That(WantedPersonPictures.GetPageUrl(Person(id: recordId)), Is.EqualTo(expected));
        }

        [Test]
        public async Task TheSmallPictureIsUsedWhenThereIsNoLargeOne()
        {
            var asked = new List<string>();
            using (var httpClient = new HttpClient(new Handler(request =>
            {
                asked.Add(request.RequestUri.AbsoluteUri);
                return request.RequestUri.AbsoluteUri == Thumbnail ? new HttpResponseMessage { Content = new ByteArrayContent(new byte[] { 1, 2 }) } : new HttpResponseMessage(HttpStatusCode.NotFound);
            })))
            {
                var content = await new WantedPersonPictures(httpClient).DownloadAsync(Person(imageUrl: Thumbnail), CancellationToken.None);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(content, Is.EqualTo(new byte[] { 1, 2 }));
                    Assert.That(asked, Is.EqualTo(new[] { Picture, Thumbnail }));
                }
            }
        }

        [Test]
        public async Task AFailedDownloadIsReported()
        {
            using (var httpClient = new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.NotFound))))
            {
                await Assert.ThatAsync(() => new WantedPersonPictures(httpClient).DownloadAsync(Person(imageUrl: Thumbnail), CancellationToken.None), Throws.InstanceOf<HttpRequestException>());
            }
        }

        [Test]
        public void ThePointUnderTheMouseStaysWhileZooming()
        {
            // The point of the picture at (0.3, -0.2) of the place: its distance from the middle of the picture, without the zoom.
            var before = new PictureView(X: 0.1f, Y: 0.05f);
            var after = before.ZoomAt(1.5f, 0.3f, -0.2f);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((0.3f - after.X) / after.Scale, Is.EqualTo((0.3f - before.X) / before.Scale).Within(0.0001));
                Assert.That((-0.2f - after.Y) / after.Scale, Is.EqualTo((-0.2f - before.Y) / before.Scale).Within(0.0001));
                Assert.That(after.ZoomAt(100, 0, 0).Zoom, Is.EqualTo(PictureView.MaximumZoom));
                Assert.That(after.ZoomAt(-100, 0, 0).Zoom, Is.EqualTo(PictureView.MinimumZoom));
            }
        }

        [Test]
        public void ARotationGoesAroundTheMiddleOfThePlace()
        {
            var view = new PictureView(X: 0.5f).Rotate(90);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(view.Angle, Is.EqualTo(90));
                Assert.That(view.X, Is.EqualTo(0).Within(0.0001));
                Assert.That(view.Y, Is.EqualTo(0.5).Within(0.0001));
                Assert.That(view.Rotate(180).Angle, Is.EqualTo(-90));
            }
        }

        [Test]
        public void APictureIsPaintedInItsOwnPlace()
        {
            using (var picture = PicturePainter.Decode(CreatePicture(Color.FromArgb(100, 100, 100), 40, 40)))
            using (var target = new Bitmap(200, 100))
            {
                using (var graphics = Graphics.FromImage(target))
                {
                    graphics.Clear(Color.White);
                    PicturePainter.Paint(graphics, picture, new Rectangle(0, 0, 100, 100), new PictureView(Zoom: 2));
                    PicturePainter.Paint(graphics, picture, new Rectangle(100, 0, 100, 100), new PictureView(Zoom: -1, Brightness: 0.2f));
                    PicturePainter.Paint(graphics, null, new Rectangle(0, 0, 200, 100), default);
                }

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(target.GetPixel(2, 2).R, Is.EqualTo(100).Within(2), "zoomed");
                    Assert.That(target.GetPixel(98, 50).R, Is.EqualTo(100).Within(2), "zoomed, at the border");
                    Assert.That(target.GetPixel(102, 50).R, Is.EqualTo(255), "the other place");
                    Assert.That(target.GetPixel(150, 50).R, Is.EqualTo(151).Within(3), "brighter");
                }
            }
        }

        [Test]
        public void TheUpperPictureLetsTheLowerOneThrough()
        {
            using (var black = PicturePainter.Decode(CreatePicture(Color.Black, 10, 10)))
            using (var white = PicturePainter.Decode(CreatePicture(Color.White, 10, 10)))
            using (var target = new Bitmap(50, 50))
            {
                using (var graphics = Graphics.FromImage(target))
                {
                    PicturePainter.Paint(graphics, black, new Rectangle(0, 0, 50, 50), default);
                    PicturePainter.Paint(graphics, white, new Rectangle(0, 0, 50, 50), default, 0.25f);
                }

                Assert.That(target.GetPixel(25, 25).R, Is.EqualTo(64).Within(3));
            }
        }

        [Test]
        public void APhotoIsTurnedAsTheCameraWasHeld()
        {
            using (var photo = new Bitmap(40, 20))
            using (var stream = new MemoryStream())
            {
                var orientation = (PropertyItem)RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
                orientation.Id = 0x0112;
                orientation.Type = 3;
                orientation.Len = 2;
                orientation.Value = new byte[] { 6, 0 };
                photo.SetPropertyItem(orientation);
                photo.Save(stream, ImageFormat.Jpeg);

                using (var picture = PicturePainter.Decode(stream.ToArray()))
                {
                    Assert.That(picture.Size, Is.EqualTo(new Size(20, 40)));
                }
            }
        }

        [Test]
        public void AFileThatIsNotAPictureIsNotShown()
        {
            Assert.That(PicturePainter.Decode(new byte[] { 1, 2, 3 }), Is.Null);
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void ThePictureOfThePreviousPersonIsNotShownUnderTheNextName()
        {
            var slow = new TaskCompletionSource<byte[]>();
            var pictures = Substitute.For<WantedPersonPictures>((HttpClient)null);
            var first = Person(name: "A", id: "1");
            var second = Person(name: "B", id: "2");
            pictures.DownloadAsync(first, Arg.Any<CancellationToken>()).Returns(slow.Task);
            pictures.DownloadAsync(second, Arg.Any<CancellationToken>()).Returns(Task.FromResult(CreatePicture(Color.Blue, 30, 30)));
            var cameras = Substitute.For<ICameraRepository>();
            cameras.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera>()));

            using (var form = new WantedPersonsForm(null, cameras, new PermissionManager<User>(), pictures, CreateSource(first, second)))
            {
                Show(form);
                var list = Find<ListView>(form);
                Assert.That(PumpUntil(() => list.VirtualListSize == 2), Is.True, "the list");

                list.SelectedIndices.Add(0);
                Assert.That(PumpUntil(() => pictures.ReceivedCalls().Any()), Is.True, "the first download");
                list.SelectedIndices.Clear();
                list.SelectedIndices.Add(1);
                Assert.That(PumpUntil(() => GetColor(form) == Color.Blue.ToArgb()), Is.True, "the second picture");
                slow.SetResult(CreatePicture(Color.Red, 30, 30));
                PumpUntil(() => false, 300);

                Assert.That(GetColor(form), Is.EqualTo(Color.Blue.ToArgb()));

                // The filter hides the row, the person is still compared.
                Find<TextBox>(form).Text = "A";
                Assert.That(PumpUntil(() => list.VirtualListSize == 1), Is.True, "the filter");
                Assert.That(GetColor(form), Is.EqualTo(Color.Blue.ToArgb()));
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void TheListCanBeFilteredWhileItsLastPersonIsSelected()
        {
            var persons = Enumerable.Range(0, 500).Select(i => Person(name: $"TESZT {i}")).ToArray();
            var pictures = Substitute.For<WantedPersonPictures>((HttpClient)null);
            var cameras = Substitute.For<ICameraRepository>();
            cameras.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera>()));

            using (var form = new WantedPersonsForm(null, cameras, new PermissionManager<User>(), pictures, CreateSource(persons)))
            {
                Show(form);
                var list = Find<ListView>(form);
                Assert.That(PumpUntil(() => list.VirtualListSize == 500), Is.True, "the list");
                list.SelectedIndices.Add(499);
                list.FocusedItem = list.Items[499];
                list.EnsureVisible(499);
                PumpUntil(() => false, 100);

                foreach (var (text, count) in new[] { ("teszt 49", 15), ("teszt 499", 1), ("nobody", 0), ("499", 1), (String.Empty, 500) })
                {
                    Find<TextBox>(form).Text = text;
                    Assert.That(PumpUntil(() => list.VirtualListSize == count), Is.True, text);
                    PumpUntil(() => false, 50);
                    Assert.That(list.SelectedIndices.Cast<int>(), Is.EqualTo(count == 0 ? Array.Empty<int>() : new[] { count - 1 }), text);
                }
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void AFrozenCameraKeepsItsPictureAndIsNotReadAnyMore()
        {
            using (var fakeCamera = new CameraPictureSourceTests.FakeMjpegCamera("200 OK"))
            {
                var camera = new Camera { Id = 2000, CameraName = "Gate", PermissionCamera = 1, StreamUrl = $"http://127.0.0.1:{fakeCamera.Port}/video" };
                var hidden = new Camera { Id = 2001, CameraName = "Hidden", PermissionCamera = 2 };
                var cameras = Substitute.For<ICameraRepository>();
                cameras.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera> { camera, hidden }));
                var pictures = Substitute.For<MapObjectPictures>(new MapObjectPicturesDependencies(null, null, null, null, null));
                pictures.Open(MapActionType.OpenCamera, 2000).Returns(_ => CameraPictureSource.Open(camera, _ => null, NullLogger.Instance));
                var permissionManager = new PermissionManager<User>();
                permissionManager.Login(new Mtf.Permissions.Models.User<User>
                {
                    Username = "test",
                    Tag = new User(),
                    IndividualPermissions = new List<Mtf.Permissions.Models.Permission> { new Mtf.Permissions.Models.Permission { PermissionGroup = typeof(CameraGroupPermissions_001_060), PermissionValue = (long)CameraGroupPermissions_001_060.Camera_001, IsAllowed = true } }
                });

                using (var form = new WantedPersonsForm(pictures, cameras, permissionManager, Substitute.For<WantedPersonPictures>((HttpClient)null), Substitute.For<WantedPersonSource>()))
                {
                    Show(form);
                    var empty = GetColor(form, CameraSide);
                    var cameraList = Find<ComboBox>(form);
                    Assert.That(cameraList.Items, Is.EqualTo(new[] { camera }));

                    cameraList.SelectedIndex = 0;
                    Assert.That(PumpUntil(() => GetColor(form, CameraSide) != empty), Is.True, "the live picture");

                    // The same button starts and freezes the camera.
                    ((Button)cameraList.Parent.Controls[cameraList.Parent.Controls.IndexOf(cameraList) + 1]).PerformClick();
                    Assert.That(PumpUntil(() => fakeCamera.OpenConnectionCount == 0), Is.True, "the stream is closed");
                    PumpUntil(() => false, 300);
                    Assert.That(GetColor(form, CameraSide), Is.Not.EqualTo(empty), "the frozen picture");
                }
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void TheListIsRefreshedAndTheSelectedPersonStays()
        {
            var updateTime = DateTime.UtcNow.AddDays(-3);
            var update = new TaskCompletionSource();
            IProgress<WantedListProgress> progress = null;
            var source = CreateSource(Person(name: "A", id: "1"), Person(name: "B", id: "2"));
            source.UpdateAsync(Arg.Do<IProgress<WantedListProgress>>(value => progress = value)).Returns(update.Task);
            var cameras = Substitute.For<ICameraRepository>();
            cameras.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera>()));

            using (var form = new WantedPersonsForm(null, cameras, new PermissionManager<User>(), Substitute.For<WantedPersonPictures>((HttpClient)null), source))
            {
                Show(form);
                var list = Find<ListView>(form);
                Assert.That(PumpUntil(() => list.VirtualListSize == 2), Is.True, "the list");
                list.SelectedIndices.Add(1);
                var button = (Button)Find<TextBox>(form).Parent.Controls[1];
                var status = Find<Label>(list.Parent);

                button.PerformClick();
                Assert.That(PumpUntil(() => progress != null), Is.True, "the update");
                progress.Report(new WantedListProgress(4, 579, 90));
                Assert.That(PumpUntil(() => status.Text.Contains("5/579")), Is.True, "the progress");
                Assert.That(button.Enabled, Is.False);

                // A is not on the list of police.hu any more, C is new.
                var now = DateTime.UtcNow;
                source.ReadAsync().Returns(Task.FromResult(new WantedList<WantedPerson>(
                    new[] { Person(name: "A", id: "1") with { LastSeenAt = updateTime }, Person(name: "B", id: "2") with { LastSeenAt = now }, Person(name: "C", id: "3") with { LastSeenAt = now } }, now)));
                update.SetResult();

                Assert.That(PumpUntil(() => list.VirtualListSize == 3 && button.Enabled), Is.True, "the new list");
                Assert.That(list.SelectedIndices.Cast<int>(), Is.EqualTo(new[] { 1 }));
                Assert.That((list.Items[0].ForeColor == SystemColors.GrayText, list.Items[1].ForeColor == SystemColors.GrayText), Is.EqualTo((true, false)));
                Assert.That(status.Text, Does.Not.Contain("579"));
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void TheListStaysWhenItCannotBeRefreshed([Values] bool isBusy)
        {
            var source = CreateSource(Person(name: "A", id: "1"));
            source.UpdateAsync(Arg.Any<IProgress<WantedListProgress>>()).Returns(Task.FromException(isBusy ? new WantedListBusyException() : new HttpRequestException("no network")));
            var cameras = Substitute.For<ICameraRepository>();
            cameras.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera>()));

            using (var form = new WantedPersonsForm(null, cameras, new PermissionManager<User>(), Substitute.For<WantedPersonPictures>((HttpClient)null), source))
            {
                Show(form);
                var list = Find<ListView>(form);
                Assert.That(PumpUntil(() => list.VirtualListSize == 1), Is.True, "the list");
                var button = (Button)Find<TextBox>(form).Parent.Controls[1];

                button.PerformClick();

                Assert.That(PumpUntil(() => Find<Label>(list.Parent).Text.Contains(isBusy ? "already" : "no network") && button.Enabled), Is.True);
                Assert.That(list.VirtualListSize, Is.EqualTo(1));
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void ADatabaseThatCannotBeReadIsShown()
        {
            var source = Substitute.For<WantedPersonSource>();
            source.IsAvailable.Returns(true);
            source.ReadAsync().Returns(Task.FromException<WantedList<WantedPerson>>(new TimeoutException("no server")));
            var cameras = Substitute.For<ICameraRepository>();
            cameras.SelectAll().Returns(new ReadOnlyCollection<Camera>(new List<Camera>()));

            using (var form = new WantedPersonsForm(null, cameras, new PermissionManager<User>(), Substitute.For<WantedPersonPictures>((HttpClient)null), source))
            {
                Show(form);

                Assert.That(PumpUntil(() => Find<Label>(Find<ListView>(form).Parent).Text.Contains("no server")), Is.True);
            }
        }

        private static WantedPerson Person(string name = "TESZT", string crime = null, string id = null, string imageUrl = null)
        {
            return new WantedPerson(id, name, crime, imageUrl, DateTime.UtcNow);
        }

        private static WantedPersonSource CreateSource(params WantedPerson[] persons)
        {
            var result = Substitute.For<WantedPersonSource>();
            result.IsAvailable.Returns(true);
            result.ReadAsync().Returns(Task.FromResult(new WantedList<WantedPerson>(persons, DateTime.UtcNow.AddMinutes(-1))));
            return result;
        }

        private static void Show(Form form)
        {
            // As in the program: with the context of NUnit the window would go on on another thread after an await.
            WindowsFormsSynchronizationContext.AutoInstall = false;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-9000, -9000);
            form.ShowInTaskbar = false;
            form.Show();
        }

        private void Application_ThreadException(object sender, ThreadExceptionEventArgs e)
        {
            windowErrors.Add(e.Exception);
        }

        /// <summary>The middle of the picture.</summary>
        private static int GetColor(Form form, int side = PersonSide)
        {
            var comparer = Find<LiveView.Controls.PictureComparer>(form);
            var canvas = comparer.Controls.Cast<Control>().Single(control => control.Dock == DockStyle.Fill);
            using (var bitmap = new Bitmap(canvas.Width, canvas.Height))
            {
                canvas.DrawToBitmap(bitmap, new Rectangle(Point.Empty, canvas.Size));
                return bitmap.GetPixel(canvas.Width * (1 + 2 * side) / 4, canvas.Height * 2 / 5).ToArgb();
            }
        }

        private static T Find<T>(Control parent) where T : Control
        {
            return parent.Controls.OfType<T>().FirstOrDefault() ?? parent.Controls.Cast<Control>().Select(Find<T>).FirstOrDefault(control => control != null);
        }

        private static bool PumpUntil(Func<bool> condition, int timeoutInMs = 5000)
        {
            var end = Environment.TickCount64 + timeoutInMs;
            while (!condition())
            {
                if (Environment.TickCount64 > end)
                {
                    return false;
                }

                Application.DoEvents();
                Thread.Sleep(10);
            }

            return true;
        }

        private static byte[] CreatePicture(Color color, int width, int height)
        {
            using (var picture = new Bitmap(width, height))
            using (var stream = new MemoryStream())
            {
                using (var graphics = Graphics.FromImage(picture))
                {
                    graphics.Clear(color);
                }

                picture.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }
        }

        private sealed class Handler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> answer;

            public Handler(Func<HttpRequestMessage, HttpResponseMessage> answer)
            {
                this.answer = answer;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(answer(request));
            }
        }
    }
}
