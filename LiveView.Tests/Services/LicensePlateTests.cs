using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Repositories.InMemory;
using LiveView.Dto;
using LiveView.Services;
using LiveView.Services.LicensePlates;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class LicensePlateTests
    {
        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Directory.CreateTempSubdirectory().FullName;
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(folder, true);
        }

        [Test]
        public void ThePlateOfACarIsRead()
        {
            using (var reader = new LicensePlateReader())
            using (var car = CreateCar("KFG-608"))
            using (var empty = new Bitmap(640, 480))
            {
                var reading = reader.Read(car).Single();

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(reading.LicensePlate, Is.EqualTo("KFG608"));
                    Assert.That(reading.Confidence, Is.GreaterThan(0.7f));
                    Assert.That(reading.Bounds.Contains(320, 330), Is.True, reading.Bounds.ToString());
                    Assert.That(reader.Read(empty), Is.Empty);
                }
            }
        }

        [Test]
        public void APlateCountsWhenItWasReadTwice()
        {
            var votes = new LicensePlateVotes();
            var time = new DateTime(2026, 1, 1);
            string Add(double seconds, string plate, float confidence = 0.9f)
            {
                return String.Join(",", votes.Add(new[] { new LicensePlateReading { LicensePlate = plate, Confidence = confidence } }, new CameraPicture(new[] { (byte)seconds }, time.AddSeconds(seconds)))
                    .Select(sighting => $"{sighting.LicensePlate} {sighting.Picture[0]} {(sighting.TimeUtc - time).TotalSeconds}"));
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Add(0, "ABC123"), Is.Empty);
                Assert.That(Add(1, "ABC128"), Is.Empty, "a wrong reading");
                Assert.That(Add(2, "ABC123"), Is.EqualTo("ABC123 0 0"), "with the picture and the time of the first reading");
                Assert.That(Add(3, "ABC123"), Is.Empty, "reported once");
                Assert.That(Add(4, "XYZ987", 0.3f) + Add(5, "XYZ987", 0.3f), Is.Empty, "uncertain");
                Assert.That(Add(30, "ABC128"), Is.Empty, "the previous reading is too old");
                var later = 4 + LicensePlateVotes.RepeatAfter.TotalSeconds;
                Assert.That(Add(later, "ABC123") + Add(later + 1, "ABC123"), Is.EqualTo($"ABC123 {(byte)later} {later}"), "it has come back");
            }
        }

        [TestCase(1000, 36, false, ExpectedResult = "KAPU-HID 100")]
        [TestCase(1000, 36, true, ExpectedResult = "HID-KAPU 100", Description = "The other direction.")]
        [TestCase(1000, 73, false, ExpectedResult = "", Description = "49 km/h, the limit is 50.")]
        [TestCase(1000, 1, false, ExpectedResult = "", Description = "3600 km/h is a misread plate.")]
        public string ACarThatIsFasterThanTheLimitIsFound(int distance, int seconds, bool backwards)
        {
            var names = new Dictionary<int, string> { { 1, "KAPU" }, { 2, "HID" } };
            var sections = new[] { new RoadSection { Id = 1, FirstCameraId = 1, SecondCameraId = 2, DistanceInMeters = distance, SpeedLimit = 50 } };
            var start = new DateTime(2026, 1, 1);
            var meter = new AverageSpeedMeter();
            LicensePlateSighting See(int cameraId, string plate, int second) => new LicensePlateSighting { CameraId = cameraId, LicensePlate = plate, TimeUtc = start.AddSeconds(second) };

            Assert.That(meter.Add(See(backwards ? 2 : 1, "ABC123", 0), sections), Is.Empty);
            Assert.That(meter.Add(See(backwards ? 1 : 2, "XYZ987", 1), sections), Is.Empty, "another car");
            Assert.That(meter.Add(See(3, "ABC123", 1), sections), Is.Empty, "a camera without a section");
            var last = See(backwards ? 1 : 2, "ABC123", seconds);
            return String.Join(",", meter.Add(last, sections)
                .Select(item => $"{names[item.First.CameraId]}-{names[last.CameraId]} {SpeedViolation.GetAverageSpeed(item.Section.DistanceInMeters, last.TimeUtc - item.First.TimeUtc):0}"));
        }

        [Test]
        public async Task TheWholePoliceListIsDownloaded()
        {
            var server = new PolicePage(Enumerable.Range(100, 23).Select(number => $"ABC-{number}").ToArray());
            var police = new PoliceWantedPlates(new HttpClient(server), TimeSpan.Zero);

            var plates = await police.DownloadAsync();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(plates, Has.Count.EqualTo(23));
                Assert.That(plates, Does.Contain("ABC122"));
                Assert.That(server.Requests, Has.Count.EqualTo(3));
                Assert.That(server.Requests.All(request => request.Contains("korozesek?")), Is.True);
                Assert.That(await police.IsWantedAsync("ABC105"), Is.True);
                Assert.That(await police.IsWantedAsync("ABC10"), Is.False);
            }
        }

        [Test]
        public void AChangedPolicePageIsAnError()
        {
            var client = new HttpClient(new PolicePage(null));
            var police = new PoliceWantedPlates(client, TimeSpan.Zero);

            Assert.That(async () => await police.DownloadAsync(), Throws.InvalidOperationException);
            Assert.That(async () => await police.IsWantedAsync("ABC123"), Throws.InvalidOperationException);
        }

        [Test]
        public async Task TheFreshListOfKalmarIsUsedOtherwiseThePoliceList()
        {
            var kalmarTime = DateTime.UtcNow.AddHours(-1);
            var server = new PolicePage("POL-111");
            var fileName = Path.Combine(folder, "sub", "plates.txt");
            WantedLicensePlates Create() => new WantedLicensePlates(new PoliceWantedPlates(new HttpClient(server), TimeSpan.Zero),
                () => (new List<string> { "KAL111" }, kalmarTime), fileName, NullLogger.Instance);

            var wanted = Create();
            await wanted.UpdateAsync();
            Assert.That((wanted.Contains("KAL111"), server.Requests.Count), Is.EqualTo((true, 0)));

            kalmarTime = DateTime.UtcNow.AddDays(-3);
            await wanted.UpdateAsync();
            Assert.That((wanted.Contains("KAL111"), wanted.Contains("POL111")), Is.EqualTo((false, true)));

            // After a restart it is read from the file, and it is not downloaded again.
            var restarted = Create();
            restarted.KeepUpToDate();
            Assert.That((restarted.Contains("POL111"), restarted.IsUpdating), Is.EqualTo((true, false)));
        }

        [Test]
        public async Task OnlyAPlateOfTheListIsSentToThePolice()
        {
            var server = new PolicePage("POL-111", "POL-222");
            var wanted = new WantedLicensePlates(new PoliceWantedPlates(new HttpClient(server), TimeSpan.Zero), () => null, Path.Combine(folder, "plates.txt"), NullLogger.Instance);
            await wanted.UpdateAsync();
            server.Requests.Clear();

            Assert.That(await wanted.CheckAsync("OWN123"), Is.EqualTo(LicensePlateStatus.NotWanted));
            Assert.That(server.Requests, Is.Empty);
            Assert.That(await wanted.CheckAsync("POL111"), Is.EqualTo(LicensePlateStatus.Wanted));

            server.Plates = new[] { "POL-222" };
            Assert.That(await wanted.CheckAsync("POL111"), Is.EqualTo(LicensePlateStatus.NotWanted), "found since the last update");
            server.Plates = null;
            Assert.That(await wanted.CheckAsync("POL222"), Is.EqualTo(LicensePlateStatus.MayBeWanted));
        }

        /// <summary>The whole way: a camera shows a car, only the wanted plate is stored.</summary>
        [TestCase("KFG-608", true)]
        [TestCase("AAA-111", false)]
        [Apartment(ApartmentState.STA)]
        public void AWantedCarIsStoredWithItsPicture(string wantedPlate, bool isWanted)
        {
            using (var carPicture = new MemoryStream())
            using (var camera = new MjpegCamera())
            using (var brokenCamera = new MjpegCamera { Picture = new byte[] { 0xFF, 0xD8, 1, 2, 3, 0xFF, 0xD9 } })
            {
                using (var car = CreateCar("KFG-608"))
                {
                    car.Save(carPicture, ImageFormat.Jpeg);
                }

                camera.Picture = carPicture.ToArray();
                var model = new Camera { Id = 5, CameraName = "Gate", StreamUrl = camera.Address, RecognizePlates = true };
                var otherModel = new Camera { Id = 6, CameraName = "Other", StreamUrl = camera.Address };
                var brokenModel = new Camera { Id = 4, CameraName = "Broken", StreamUrl = brokenCamera.Address, RecognizePlates = true };
                var cameras = Substitute.For<ICameraRepository>();
                cameras.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<Camera>(new List<Camera> { brokenModel, model, otherModel }));
                var stored = new InMemoryReadLicensePlateRepository();
                foreach (var old in stored.SelectAll())
                {
                    stored.Delete(old.Id);
                }

                var wanted = new WantedLicensePlates(new PoliceWantedPlates(new HttpClient(new PolicePage(wantedPlate)), TimeSpan.Zero), () => null, Path.Combine(folder, "plates.txt"), NullLogger.Instance);
                wanted.UpdateAsync().Wait();
                LicensePlateSighting seen = null;
                var sections = Substitute.For<IRoadSectionRepository>();
                sections.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<RoadSection>(new List<RoadSection>()));
                using (var monitor = new LicensePlateMonitor(cameras, stored, sections, Substitute.For<ISpeedViolationRepository>(), wanted, _ => true, item => CameraPictureSource.Open(item, _ => null, NullLogger.Instance), NullLogger.Instance))
                {
                    monitor.Seen += (sender, sighting) => seen = sighting;
                    monitor.Start();
                    var end = DateTime.UtcNow.AddSeconds(20);
                    while (seen == null && DateTime.UtcNow < end)
                    {
                        Application.DoEvents();
                        Thread.Sleep(10);
                    }

                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(monitor.CameraCount, Is.EqualTo(2));
                        Assert.That((seen?.LicensePlate, seen?.CameraId), Is.EqualTo(("KFG608", 5)));
                        Assert.That(seen?.Status, Is.EqualTo(isWanted ? LicensePlateStatus.Wanted : LicensePlateStatus.NotWanted));
                        Assert.That(stored.SelectAll().Select(plate => plate.LicensePlate), Is.EqualTo(isWanted ? new[] { "KFG608" } : Array.Empty<string>()));
                        Assert.That(monitor.Sightings, Has.Count.EqualTo(isWanted ? 0 : 1));
                    }
                }
            }
        }

        /// <summary>The whole way: the same car appears on a camera, and on another one 3 seconds later. No camera is set to read the plates, only the road section needs it.</summary>
        [Test]
        [Apartment(ApartmentState.STA)]
        public void ATooFastCarIsStoredWithTheTwoPictures()
        {
            using (var firstCamera = new MjpegCamera())
            using (var secondCamera = new MjpegCamera())
            using (var car = CreateCar("KFG-608"))
            using (var road = new Bitmap(car.Width, car.Height))
            {
                byte[] ToJpeg(Bitmap bitmap)
                {
                    using (var stream = new MemoryStream())
                    {
                        bitmap.Save(stream, ImageFormat.Jpeg);
                        return stream.ToArray();
                    }
                }

                var carPicture = ToJpeg(car);
                var roadPicture = ToJpeg(road);
                firstCamera.Picture = carPicture;
                secondCamera.Picture = roadPicture;
                var cameras = Substitute.For<ICameraRepository>();
                cameras.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<Camera>(new List<Camera>
                {
                    new Camera { Id = 15, CameraName = "Gate", StreamUrl = firstCamera.Address },
                    new Camera { Id = 16, CameraName = "Bridge", StreamUrl = secondCamera.Address }
                }));
                var sections = Substitute.For<IRoadSectionRepository>();
                sections.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<RoadSection>(new List<RoadSection>
                {
                    new RoadSection { Id = 1, FirstCameraId = 15, SecondCameraId = 16, DistanceInMeters = 100, SpeedLimit = 30 }
                }));
                var plates = new InMemoryReadLicensePlateRepository();
                var violations = new InMemorySpeedViolationRepository();
                var wanted = new WantedLicensePlates(new PoliceWantedPlates(new HttpClient(new PolicePage("AAA-111")), TimeSpan.Zero), () => null, Path.Combine(folder, "plates.txt"), NullLogger.Instance);
                wanted.UpdateAsync().Wait();
                SpeedViolation violation = null;
                using (var monitor = new LicensePlateMonitor(cameras, plates, sections, violations, wanted, _ => true, item => CameraPictureSource.Open(item, _ => null, NullLogger.Instance), NullLogger.Instance))
                {
                    var secondStart = DateTime.MaxValue;
                    monitor.Seen += (sender, sighting) =>
                    {
                        if (sighting.CameraId == 15)
                        {
                            secondStart = sighting.TimeUtc.AddSeconds(3);
                        }
                    };
                    monitor.Speeding += (sender, item) => violation = item;
                    monitor.Start();
                    var end = DateTime.UtcNow.AddSeconds(25);
                    while (violation == null && DateTime.UtcNow < end)
                    {
                        if (DateTime.UtcNow >= secondStart)
                        {
                            secondCamera.Picture = carPicture;
                        }

                        Application.DoEvents();
                        Thread.Sleep(10);
                    }
                }

                Assert.That(violation, Is.Not.Null);
                using (Assert.EnterMultipleScope())
                {
                    // 100 m in 3 s is 120 km/h; the second camera is seen up to about a second later.
                    Assert.That(violation.AverageSpeed, Is.InRange(80, 121));
                    Assert.That((violation.LicensePlate, violation.FirstCameraId, violation.SecondCameraId), Is.EqualTo(("KFG608", 15, 16)));
                    Assert.That(plates.Select(violation.FirstReadLicensePlateId).Image, Is.EqualTo(carPicture));
                    Assert.That(plates.Select(violation.SecondReadLicensePlateId).CameraId, Is.EqualTo(16));
                }

                violations.Delete(violation.Id);
                Assert.That((plates.Select(violation.FirstReadLicensePlateId), plates.Select(violation.SecondReadLicensePlateId)), Is.EqualTo(((ReadLicensePlate)null, (ReadLicensePlate)null)));
            }
        }

        private static Bitmap CreateCar(string plate)
        {
            var result = new Bitmap(640, 480);
            using (var graphics = Graphics.FromImage(result))
            using (var font = new Font("Arial", 21, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                graphics.Clear(Color.Gray);
                graphics.FillRectangle(Brushes.DarkSlateGray, 170, 170, 300, 110);
                graphics.FillRectangle(Brushes.Firebrick, 130, 230, 380, 140);
                graphics.FillEllipse(Brushes.Ivory, 140, 265, 55, 35);
                graphics.FillEllipse(Brushes.Ivory, 445, 265, 55, 35);
                var bounds = new Rectangle(255, 316, 130, 28);
                graphics.FillRectangle(Brushes.White, bounds);
                graphics.FillRectangle(Brushes.MediumBlue, bounds.X, bounds.Y, 11, bounds.Height);
                graphics.DrawRectangle(Pens.Black, bounds);
                graphics.DrawString(plate, font, Brushes.Black, new RectangleF(bounds.X + 11, bounds.Y + 1, bounds.Width - 11, bounds.Height), format);
            }

            return result;
        }

        /// <summary>Answers like the search page of police.hu; <see cref="Plates"/> is null: another page.</summary>
        private sealed class PolicePage : HttpMessageHandler
        {
            public PolicePage(params string[] plates)
            {
                Plates = plates;
            }

            public string[] Plates { get; set; }

            public List<string> Requests { get; } = new List<string>();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var url = request.RequestUri.ToString();
                Requests.Add(url);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Plates == null ? "<html>Maintenance</html>" : GetHtml(url)) });
            }

            private string GetHtml(string url)
            {
                var query = url.Substring(url.IndexOf('?') + 1).Split('&').Select(item => item.Split('=')).ToDictionary(item => item[0], item => item[1]);
                var plate = query["ent_forg_rendsz_rendszam"];
                var found = Plates.Where(item => plate.Length == 0 || PoliceWantedPlates.Normalize(item) == plate).ToList();
                var page = query.TryGetValue("page", out var number) ? Int32.Parse(number) : 0;
                var html = new StringBuilder("<input name=\"ent_forg_rendsz_rendszam\"/><div role=\"row\">Rendszám</div>");
                if (found.Count > 0)
                {
                    html.Append($"<p>Összes találat: {found.Count}</p>");
                }

                foreach (var item in found.Skip(page * 10).Take(10))
                {
                    html.Append($"<div role=\"row\"><div class=\"column col_2\" role=\"cell\"> <span class=\"label\"> Rendszám: </span>{item} </div></div>");
                }

                return html.ToString();
            }
        }

        /// <summary>Sends the same picture again and again.</summary>
        private sealed class MjpegCamera : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);

            public MjpegCamera()
            {
                listener.Start();
                _ = Task.Run(async () =>
                {
                    try
                    {
                        while (true)
                        {
                            var client = await listener.AcceptTcpClientAsync();
                            _ = Task.Run(() => ServeAsync(client));
                        }
                    }
                    catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException)
                    {
                        // The test has ended.
                    }
                });
            }

            public byte[] Picture { get; set; }

            public string Address => $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";

            public void Dispose()
            {
                listener.Stop();
            }

            private async Task ServeAsync(TcpClient client)
            {
                using (client)
                {
                    try
                    {
                        var stream = client.GetStream();
                        _ = await stream.ReadAsync(new byte[4096]);
                        await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: multipart/x-mixed-replace; boundary=b\r\n\r\n"));
                        while (true)
                        {
                            await stream.WriteAsync(Encoding.ASCII.GetBytes($"--b\r\nContent-Type: image/jpeg\r\nContent-Length: {Picture.Length}\r\n\r\n"));
                            await stream.WriteAsync(Picture);
                            await stream.WriteAsync(Encoding.ASCII.GetBytes("\r\n"));
                            await Task.Delay(100);
                        }
                    }
                    catch (IOException)
                    {
                        // The client has closed the connection.
                    }
                }
            }
        }
    }
}
