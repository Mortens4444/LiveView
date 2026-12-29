using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Repositories.InMemory;
using LiveView.Controls;
using LiveView.Dto;
using LiveView.Forms;
using LiveView.Recording;
using LiveView.Services;
using LiveView.Services.LicensePlates;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Network;
using Mtf.Network.Interfaces;
using Mtf.Network.Services;
using Mtf.Permissions.Services;
using Mtf.Police.Interfaces;
using Mtf.Police.Models;
using Mtf.Police.Services;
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
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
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
                return String.Join(",", votes.Add(new[] { new LicensePlateReading { LicensePlate = plate, Confidence = confidence, Bounds = new Rectangle(100, 100, 90, 30) } }, new CameraPicture(new[] { (byte)seconds }, time.AddSeconds(seconds)))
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
                var later = 31 + LicensePlateVotes.RepeatInSamePlaceAfter.TotalSeconds;
                Assert.That(Add(later, "ABC123") + Add(later + 1, "ABC123"), Is.EqualTo($"ABC123 {(byte)later} {later}"), "it has come back");
            }
        }

        /// <summary>Ten pictures in a second: "m" is a picture on which something moves, "s" is a still one, "*n" repeats it. The result is the index of the pictures that are read.</summary>
        [TestCase("m*21", ExpectedResult = "0 5 10 15 20", Description = "Twice in a second while something moves.")]
        [TestCase("s*60", ExpectedResult = "0 5 10 15 20", Description = "Only the first pictures when nothing moves.")]
        [TestCase("s*40 m*1 s*40", ExpectedResult = "0 5 10 15 20 40 45 50 55 60", Description = "A car after a still picture is read at once, not half a second later.")]
        [TestCase("s*22 m*1 s*40", ExpectedResult = "0 5 10 15 20 25 30 35 40 45", Description = "A motion that comes too early is read on the next picture.")]
        public string ThePlatesAreReadAtMostTwiceInASecond(string pictures)
        {
            var filter = new LicensePlatePictureFilter();
            var luma = new byte[MotionDetector.SampleLength];
            var result = new List<int>();
            var index = 0;
            foreach (Match match in Regex.Matches(pictures, @"(?<kind>[ms])\*(?<count>\d+)"))
            {
                for (var i = 0; i < Int32.Parse(match.Groups["count"].Value); i++, index++)
                {
                    if (match.Groups["kind"].Value == "m")
                    {
                        // A tenth of the picture changes: a change of the whole picture is only a change of the light.
                        luma = luma.Select((value, pixel) => pixel < luma.Length / 10 ? (byte)(200 - value) : value).ToArray();
                    }

                    if (filter.ShouldRead(luma, new DateTime(2026, 1, 1).AddMilliseconds(index * 100)))
                    {
                        result.Add(index);
                    }
                }
            }

            return String.Join(" ", result);
        }

        [Test]
        public void ThePlatesAreReadAfterTheClockWasSetBack()
        {
            var filter = new LicensePlatePictureFilter();
            var luma = new byte[MotionDetector.SampleLength];
            var time = new DateTime(2026, 1, 1);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(filter.ShouldRead(luma, time), Is.True);
                Assert.That(filter.ShouldRead(luma, time.AddMilliseconds(100)), Is.False);
                Assert.That(filter.ShouldRead(luma, time.AddHours(-1)), Is.True);
            }
        }

        /// <summary>Four pictures in a second: "plate x-coordinate", "-" is a picture without a plate, "_" is no picture (nothing moves), "*n" repeats it, "|" is the edge of the picture, "?" is an uncertain reading.</summary>
        [TestCase("ABC123:300 *8 -*12 ABC123:20 *8", ExpectedResult = "ABC123@0 ABC123@20", Description = "It has gone away and come back, elsewhere.")]
        [TestCase("ABC123:300 *8 -*12 ABC123:310 *8", ExpectedResult = "ABC123@0", Description = "Somebody stood in front of the parking car.")]
        [TestCase("ABC123:300 *8 -*4 _*20 ABC123:20 *8", ExpectedResult = "ABC123@0 ABC123@32", Description = "Nothing moved until it came back.")]
        [TestCase("ABC123:300 *8 _*20 ABC123:320 *8", ExpectedResult = "ABC123@0", Description = "It has stopped in the picture.")]
        [TestCase("ABC123:300 *8 -*4 ABC123:20 *8", ExpectedResult = "ABC123@0", Description = "Not read for a second while it moved.")]
        [TestCase("ABC123:300 *8 A8C128:320?*20 ABC123:20 *8", ExpectedResult = "ABC123@0", Description = "Read wrong for a while.")]
        [TestCase("ABC123:300 *8 XYZ:300?*20 ABC123:20 *8", ExpectedResult = "ABC123@0", Description = "Something is read in its place.")]
        [TestCase("BC123:0|*3 ABC123:20 *8 ABC12:400|*3", ExpectedResult = "ABC123@3", Description = "Only a part of it is in the picture.")]
        [TestCase("ABC123:300 *8 XYZ987:20 *20 ABC123:20 *8", ExpectedResult = "ABC123@0 XYZ987@8 ABC123@28", Description = "Another car came between them.")]
        [TestCase("ABC123:300 *8 XYZ987:300 *20 ABC123:300 *8", ExpectedResult = "ABC123@0 XYZ987@8 ABC123@28", Description = "Another car stood in the same place.")]
        public string EveryPassingOfACarIsReported(string pictures)
        {
            var votes = new LicensePlateVotes();
            var result = new List<string>();
            var index = 0;
            foreach (Match match in Regex.Matches(pictures, @"(?:-|(?<still>_)|(?<plate>\w+):(?<x>\d+)(?<kind>[|?]?)) ?(?:\*(?<count>\d+))?"))
            {
                var readings = !match.Groups["plate"].Success ? Array.Empty<LicensePlateReading>() : new[]
                {
                    new LicensePlateReading
                    {
                        LicensePlate = match.Groups["plate"].Value,
                        Confidence = match.Groups["kind"].Value == "?" ? 0.4f : 0.9f,
                        IsAtEdge = match.Groups["kind"].Value == "|",
                        Bounds = new Rectangle(Int32.Parse(match.Groups["x"].Value), 100, 90, 30)
                    }
                };
                for (var i = 0; i < Int32.Parse(match.Groups["count"].Value); i++, index++)
                {
                    if (match.Groups["still"].Success)
                    {
                        continue;
                    }

                    result.AddRange(votes.Add(readings, new CameraPicture(new[] { (byte)index }, new DateTime(2026, 1, 1).AddSeconds(index * 0.25))).Select(sighting => $"{sighting.LicensePlate}@{sighting.Picture[0]}"));
                }
            }

            return String.Join(" ", result);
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

        /// <summary>The whole way: a camera shows a car, only the wanted plate is stored.</summary>
        [TestCase("KFG608", true, LicensePlateStatus.Wanted)]
        [TestCase("KFG608", null, LicensePlateStatus.MayBeWanted)]
        [TestCase("KFG608", false, LicensePlateStatus.NotWanted, Description = "Found since the last update of the list.")]
        [TestCase("AAA111", true, LicensePlateStatus.NotWanted, Description = "Another plate is wanted.")]
        [Apartment(ApartmentState.STA)]
        public void AWantedCarIsStoredWithItsPicture(string wantedPlate, bool? isWantedNow, LicensePlateStatus expectedStatus)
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

                var wanted = CreateWantedPlates(wantedPlate, isWantedNow);
                var isWanted = expectedStatus != LicensePlateStatus.NotWanted;
                LicensePlateSighting seen = null;
                var sections = Substitute.For<IRoadSectionRepository>();
                sections.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<RoadSection>(new List<RoadSection>()));
                using (var monitor = new LicensePlateMonitor(cameras, stored, sections, Substitute.For<ISpeedViolationRepository>(), CreateLog(new InMemorySeenLicensePlateRepository(), false), wanted, _ => true, item => CameraPictureSource.Open(item, _ => null, NullLogger.Instance), NullLogger.Instance))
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
                        Assert.That(seen?.Status, Is.EqualTo(expectedStatus));
                        Assert.That(stored.SelectAll().Select(plate => plate.LicensePlate), Is.EqualTo(isWanted ? new[] { "KFG608" } : Array.Empty<string>()));
                        Assert.That(monitor.Sightings, Has.Count.EqualTo(isWanted ? 0 : 1));
                    }
                }
            }
        }

        /// <summary>The plate is on two pictures: it is stored once, without a picture, and only when it is turned on.</summary>
        [Test]
        [Apartment(ApartmentState.STA)]
        public void ThePlatesOfAVideoSourceOfAnAgentAreRead()
        {
            var cameras = Substitute.For<ICameraRepository>();
            cameras.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<Camera>(new List<Camera> { new Camera { Id = 5, CameraName = "Gate", RecognizePlates = true } }));
            var sections = Substitute.For<IRoadSectionRepository>();
            sections.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<RoadSection>(new List<RoadSection>()));
            LicensePlateSighting seen = null;
            using (var stop = new CancellationTokenSource())
            using (var agent = new ImageCaptureServer(new CarPicture(), "0") { Password = "made up password", Compress = true })
            {
                var port = agent.StartVideoCaptureServer(stop).ListenerPortOfServer;
                using (var monitor = new LicensePlateMonitor(cameras, new InMemoryReadLicensePlateRepository(), sections, Substitute.For<ISpeedViolationRepository>(), CreateLog(new InMemorySeenLicensePlateRepository(), false),
                    CreateWantedPlates("AAA111"), _ => true, _ => CameraPictureSource.Open("127.0.0.1", "plates", () => port, () => "made up password", NullLogger.Instance), NullLogger.Instance))
                {
                    monitor.Seen += (sender, sighting) => seen = sighting;
                    monitor.Start();
                    var end = DateTime.UtcNow.AddSeconds(20);
                    while (seen == null && DateTime.UtcNow < end)
                    {
                        Application.DoEvents();
                        Thread.Sleep(10);
                    }
                }

                stop.Cancel();
            }

            Assert.That(seen?.LicensePlate, Is.EqualTo("KFG608"));
            Assert.That(FrameDecoder.IsWebP(seen.Picture), Is.True);
            using (var picture = new LicensePlatePicture())
            {
                Assert.That(() => picture.ShowPicture(seen.Picture), Throws.Nothing);
            }
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void TheCamerasCanBeChosenInTheWindowOfThePlates()
        {
            var gate = new Camera { Id = 5, CameraName = "Gate", PermissionCamera = 1 };
            var yard = new Camera { Id = 6, CameraName = "Yard", PermissionCamera = 2 };
            var cameras = Substitute.For<ICameraRepository>();
            cameras.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<Camera>(new List<Camera> { yard, gate }));
            cameras.Select(5).Returns(gate);
            var user = new Mtf.Permissions.Models.User<User> { Tag = new User { Id = 1 }, Groups = new List<Mtf.Permissions.Models.Group>() };
            var group = new Mtf.Permissions.Models.Group { Id = 1 };
            group.Permissions.Add(new Mtf.Permissions.Models.Permission { PermissionGroup = typeof(Mtf.Permissions.Enums.CameraManagementPermissions), PermissionValue = Convert.ToInt64(Mtf.Permissions.Enums.CameraManagementPermissions.Update) });
            group.Permissions.Add(new Mtf.Permissions.Models.Permission
            {
                PermissionGroup = typeof(Mtf.Permissions.Enums.CameraManagementPermissions).Assembly.GetType($"Mtf.Permissions.Enums.{PermissionManager.GetCameraGroupPermissionName(1)}"),
                PermissionValue = Convert.ToInt64(PermissionManager.GetCameraPermissionValue(1))
            });
            user.Groups.Add(group);
            var permissionManager = new PermissionManager<User>();
            permissionManager.Login(user);
            var stored = new InMemoryReadLicensePlateRepository();
            var sections = Substitute.For<IRoadSectionRepository>();
            sections.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<RoadSection>(new List<RoadSection>()));
            var violations = new InMemorySpeedViolationRepository();
            using (var monitor = new LicensePlateMonitor(cameras, stored, sections, violations, CreateLog(new InMemorySeenLicensePlateRepository(), false), CreateWantedPlates("AAA111"), _ => true, _ => null, NullLogger.Instance))
            using (var form = new LicensePlatesForm(monitor, stored, sections, violations, cameras, permissionManager, NullLogger<MainForm>.Instance))
            using (var menu = form.CreateCameraMenu())
            {
                var items = menu.Items.Cast<ToolStripMenuItem>().ToList();
                Assert.That(items.Select(item => (item.Text.Split(' ')[0], item.Enabled, item.Checked)), Is.EqualTo(new[] { ("Gate", true, false), ("Yard", false, false) }));

                items[0].PerformClick();

                cameras.Received(1).Update(gate);
                using (var changed = form.CreateCameraMenu())
                {
                    Assert.That((gate.RecognizePlates, ((ToolStripMenuItem)changed.Items[0]).Checked), Is.EqualTo((true, true)));
                }
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        [Apartment(ApartmentState.STA)]
        public void EveryPlateIsStoredWhenItIsTurnedOn(bool isOn)
        {
            using (var camera = new MjpegCamera())
            using (var car = CreateCar("KFG-608"))
            using (var carPicture = new MemoryStream())
            {
                car.Save(carPicture, ImageFormat.Jpeg);
                camera.Picture = carPicture.ToArray();
                var cameras = Substitute.For<ICameraRepository>();
                cameras.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<Camera>(new List<Camera> { new Camera { Id = 5, CameraName = "Gate", StreamUrl = camera.Address, RecognizePlates = true } }));
                var sections = Substitute.For<IRoadSectionRepository>();
                sections.SelectAll().Returns(new System.Collections.ObjectModel.ReadOnlyCollection<RoadSection>(new List<RoadSection>()));
                var plates = new InMemorySeenLicensePlateRepository();
                plates.DeleteAll();
                plates.Insert(new SeenLicensePlate { CameraId = 5, LicensePlate = "OLD123", SeenDate = DateTime.UtcNow.AddDays(-4) });
                LicensePlateSighting seen = null;
                using (var monitor = new LicensePlateMonitor(cameras, new InMemoryReadLicensePlateRepository(), sections, Substitute.For<ISpeedViolationRepository>(), CreateLog(plates, isOn, 3), CreateWantedPlates("AAA111"),
                    _ => true, item => CameraPictureSource.Open(item, _ => null, NullLogger.Instance), NullLogger.Instance))
                {
                    monitor.Seen += (sender, sighting) => seen = sighting;
                    monitor.Start();
                    var end = DateTime.UtcNow.AddSeconds(20);
                    while (seen == null && DateTime.UtcNow < end)
                    {
                        Application.DoEvents();
                        Thread.Sleep(10);
                    }
                }

                Assert.That(seen?.LicensePlate, Is.EqualTo("KFG608"));
                Assert.That(seen.IsLogged, Is.EqualTo(isOn));
                Assert.That(plates.SelectAll().Select(plate => (plate.LicensePlate, plate.CameraId, plate.SeenDate, plate.Status)),
                    Is.EqualTo(isOn ? new[] { ("KFG608", 5, seen.TimeUtc, LicensePlateStatus.NotWanted) } : Array.Empty<(string, int, DateTime, LicensePlateStatus)>()), "the old one is deleted in both cases");
            }
        }

        [Test]
        public async Task TheOldPlatesAreDeletedAtOnceWhenTheDaysAreChangedAndOnceInAnHourOtherwise()
        {
            var plates = new InMemorySeenLicensePlateRepository();
            plates.DeleteAll();
            void See(string plate, int daysAgo) => plates.Insert(new SeenLicensePlate { CameraId = 5, LicensePlate = plate, SeenDate = DateTime.UtcNow.AddDays(-daysAgo).AddMinutes(-1) });
            string Stored() => String.Join(" ", plates.SelectAll().Select(plate => plate.LicensePlate));
            See("AAA008", 8);
            See("AAA005", 5);
            See("AAA001", 1);
            var log = CreateLog(plates, true, SeenLicensePlateLog.DefaultRetentionDays);

            await log.DeleteOldAsync();
            Assert.That(Stored(), Is.EqualTo("AAA005 AAA001"));

            See("BBB008", 8);
            await log.DeleteOldAsync();
            Assert.That(Stored(), Is.EqualTo("AAA005 AAA001 BBB008"), "it was cleaned just now");

            await log.SaveSettingsAsync(false, 3);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Stored(), Is.EqualTo("AAA001"));
                Assert.That((log.IsEnabled, log.RetentionDays), Is.EqualTo((false, 3)));
            }
        }

        /// <summary>E.g. the table is missing from an older database: the wanted cars have to be shown all the same.</summary>
        [Test]
        public async Task AnErrorOfTheDatabaseDoesNotStopTheRecognition()
        {
            var plates = Substitute.For<ISeenLicensePlateRepository>();
            plates.When(repository => repository.Insert(Arg.Any<SeenLicensePlate>())).Do(_ => throw new InvalidOperationException("no table"));
            plates.When(repository => repository.DeleteBefore(Arg.Any<DateTime>())).Do(_ => throw new InvalidOperationException("no table"));
            var log = CreateLog(plates, true);

            await log.DeleteOldAsync();

            Assert.That(await log.AddAsync(new LicensePlateSighting { LicensePlate = "ABC123" }), Is.False);
        }

        [Test]
        [Apartment(ApartmentState.STA)]
        public void ThePageOfAllPlatesSearchesAndShowsTheNewOnes()
        {
            var plates = new InMemorySeenLicensePlateRepository();
            plates.DeleteAll();
            foreach (var (camera, plate) in new[] { (5, "ABC123"), (5, "XYZ987"), (6, "ABC456") })
            {
                plates.Insert(new SeenLicensePlate { CameraId = camera, LicensePlate = plate, SeenDate = DateTime.UtcNow, Status = LicensePlateStatus.NotWanted });
            }

            using (var monitor = new LicensePlateMonitor(Substitute.For<ICameraRepository>(), Substitute.For<IReadLicensePlateRepository>(), Substitute.For<IRoadSectionRepository>(), Substitute.For<ISpeedViolationRepository>(),
                CreateLog(plates, true), CreateWantedPlates("AAA111"), _ => true, _ => null, NullLogger.Instance))
            using (var view = new SeenLicensePlatesView(monitor, new Dictionary<int, Camera> { { 5, new Camera { Id = 5, CameraName = "Gate" } } }, new PermissionManager<User>(), NullLogger<MainForm>.Instance))
            {
                IEnumerable<Control> All(Control parent) => parent.Controls.Cast<Control>().SelectMany(child => All(child).Prepend(child));
                var list = All(view).OfType<ListView>().Single();
                string Shown() => String.Join(" ", list.Items.Cast<ListViewItem>().Select(item => item.SubItems[2].Text));

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Shown(), Is.EqualTo("XYZ987 ABC123"), "without the camera that the user may not watch");
                    Assert.That(All(view).OfType<CheckBox>().Single().Checked, Is.True);
                    Assert.That(All(view).OfType<CheckBox>().Single().Parent.Enabled, Is.False, "nobody is logged in");
                    Assert.That(All(view).OfType<Button>().Last().Enabled, Is.False);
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
                var wanted = CreateWantedPlates("AAA111");
                SpeedViolation violation = null;
                using (var monitor = new LicensePlateMonitor(cameras, plates, sections, violations, CreateLog(new InMemorySeenLicensePlateRepository(), false), wanted, _ => true, item => CameraPictureSource.Open(item, _ => null, NullLogger.Instance), NullLogger.Instance))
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

        private static SeenLicensePlateLog CreateLog(ISeenLicensePlateRepository repository, bool isOn, int days = 7)
        {
            var values = new Dictionary<Setting, object> { { Setting.StoreSeenLicensePlates, isOn }, { Setting.SeenLicensePlateRetentionDays, days } };
            var options = Substitute.For<IGeneralOptionsRepository>();
            options.Get(Arg.Any<Setting>(), Arg.Any<bool>()).Returns(call => (bool)values[call.Arg<Setting>()]);
            options.Get(Arg.Any<Setting>(), Arg.Any<int>()).Returns(call => (int)values[call.Arg<Setting>()]);
            options.When(repository => repository.Set(Arg.Any<Setting>(), Arg.Any<bool>())).Do(call => values[call.Arg<Setting>()] = call.Arg<bool>());
            options.When(repository => repository.Set(Arg.Any<Setting>(), Arg.Any<int>())).Do(call => values[(Setting)call.Args()[0]] = (int)call.Args()[1]);
            return new SeenLicensePlateLog(repository, options, NullLogger.Instance);
        }

        /// <summary>A list of one wanted plate. <paramref name="isWantedNow"/>: what police.hu answers about it; null when it cannot be asked.</summary>
        private WantedPlateCache CreateWantedPlates(string plate, bool? isWantedNow = true)
        {
            var police = Substitute.For<IKoralService>();
            police.FetchListingPageAsync(0, Arg.Any<CancellationToken>()).Returns(new KoralListingPageResult(0, 1, new[] { new KoralListingRow(plate, plate, null, null, null) }));
            police.CheckPlateAsync(plate, Arg.Any<CancellationToken>()).Returns(new KoralSearchResult(plate, plate, isWantedNow == true, 1, null, String.Empty) { IsPageRecognized = isWantedNow != null });
            var result = new WantedPlateCache(police, Path.Combine(folder, "plates.txt"), NullLogger.Instance);
            result.UpdateAsync().Wait();
            return result;
        }

        private sealed class CarPicture : IImageSource
        {
            public Task<byte[]> CaptureAsync(CancellationToken token)
            {
                using (var car = CreateCar("KFG-608"))
                using (var stream = new MemoryStream())
                {
                    car.Save(stream, ImageFormat.Png);
                    return Task.FromResult(stream.ToArray());
                }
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
