using Database.Enums;
using Database.Models;
using Database.Repositories;
using Database.Services;
using Microsoft.Data.SqlClient;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Database.Tests.Repositories
{
    /// <summary>
    /// Runs the repositories with their real SQL scripts on the tables of LiveView, created in tempdb (and dropped at the end):
    /// the database of LiveView is not touched. Needs the local SQL Server, like SqlSyntaxTests.
    /// </summary>
    [TestFixture]
    [NonParallelizable]
    public class SqlRepositoryTests
    {
        private const string ConnectionString = "Data Source=localhost\\SQLEXPRESS;Initial Catalog=tempdb;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;";

        private string originalConnectionString;
        private int videoServerId;

        [OneTimeSetUp]
        public void CreateTables()
        {
            originalConnectionString = DatabaseInitializer.ConnectionString;
            DatabaseInitializer.InitializeWithConnectionString(ConnectionString);
            DropTables();
            new Mtf.Database.BaseRepository(ConnectionString).Execute("Setup.CreateTables");
        }

        [OneTimeTearDown]
        public void DropTablesAtTheEnd()
        {
            DropTables();
            DatabaseInitializer.ConnectionString = originalConnectionString;
        }

        [SetUp]
        public void SetUp()
        {
            videoServerId = InsertVideoServer("server");
        }

        [Test]
        public void CreateTablesKeepsTheExistingTables()
        {
            Execute("INSERT INTO Users (Fullname, NeededSecondaryLogonPriority, SecondaryLogonPriority) VALUES ('existing', 0, 0)");

            new Mtf.Database.BaseRepository(ConnectionString).Execute("Setup.CreateTables");

            Assert.That(new UserRepository().SelectAll().Single(user => user.FullName == "existing").Active, Is.True);
        }

        [Test]
        public void DeletingACameraDeletesItsFunctionsAndReleasesItsPartner()
        {
            var cameraId = InsertCamera("camera");
            var partnerId = InsertCamera("partner");
            Execute($"UPDATE Cameras SET PartnerCameraId = {cameraId} WHERE Id = {partnerId}");
            InsertCameraFunction(cameraId);
            InsertCameraFunction(partnerId);

            new CameraRepository().Delete(cameraId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Scalar($"SELECT COUNT(*) FROM Cameras WHERE Id = {cameraId}"), Is.Zero);
                Assert.That(Scalar($"SELECT COUNT(*) FROM CameraFunctions WHERE CameraId = {cameraId}"), Is.Zero);
                Assert.That(Scalar($"SELECT COUNT(*) FROM Cameras WHERE Id = {partnerId} AND PartnerCameraId IS NULL"), Is.EqualTo(1));
                Assert.That(Scalar($"SELECT COUNT(*) FROM CameraFunctions WHERE CameraId = {partnerId}"), Is.EqualTo(1));
            }
        }

        [Test]
        public void TheCamerasWithSavedImagesOrLicensePlatesAreFound()
        {
            var cameraIds = new[] { "nothing", "image", "plate", "not asked" }.Select(name => InsertCamera(name)).ToArray();
            const string InsertImage = "INSERT INTO SavedImages (CameraId, EventDate, Image, StoreDate) OUTPUT INSERTED.Id VALUES ({0}, GETDATE(), 0x00, GETDATE())";
            // The image of the license plate belongs to another camera.
            var imageId = Scalar(String.Format(InsertImage, cameraIds[1]));
            Scalar(String.Format(InsertImage, cameraIds[3]));
            Execute($"INSERT INTO ReadLicensePlates (ReadDate, LicensePlate, CameraId, ImageId, Confidence) VALUES (GETDATE(), 'ABC-123', {cameraIds[2]}, {imageId}, 100)");

            var found = new CameraRepository().SelectCamerasWithSavedData(cameraIds.Take(3)).Select(camera => camera.CameraName);

            Assert.That(found, Is.EqualTo(new[] { "image", "plate" }));
            Assert.That(() => new CameraRepository().Delete(cameraIds[1]), Throws.Exception, "This is why they have to be found before the deletion.");
        }

        [Test]
        public void ALicensePlateIsStoredAndDeletedWithItsPicture()
        {
            var cameraId = InsertCamera("gate");
            var repository = new ReadLicensePlateRepository();
            var readDate = new DateTime(2026, 12, 28, 10, 0, 0);

            var id = repository.InsertAndReturnId<int>(new ReadLicensePlate { CameraId = cameraId, LicensePlate = "ABC123", ReadDate = readDate, Confidence = 97, Status = LicensePlateStatus.Wanted, Image = new byte[] { 1, 2 } });

            var stored = repository.Select(id);
            var listed = repository.SelectAll().Single(plate => plate.Id == id);
            using (Assert.EnterMultipleScope())
            {
                Assert.That((stored.CameraId, stored.LicensePlate, stored.ReadDate, stored.Confidence, stored.Status), Is.EqualTo((cameraId, "ABC123", readDate, 97, LicensePlateStatus.Wanted)));
                Assert.That(stored.Image, Is.EqualTo(new byte[] { 1, 2 }));
                Assert.That((listed.LicensePlate, listed.Image), Is.EqualTo(("ABC123", (byte[])null)));
            }

            repository.Delete(id);

            Assert.That(repository.Select(id), Is.Null);
            Assert.That(Scalar($"SELECT COUNT(*) FROM SavedImages WHERE CameraId = {cameraId}"), Is.Zero);
        }

        [Test]
        public void ASpeedViolationIsListedWithItsTwoPlatesAndDeletedWithTheOneThatIsNotWanted()
        {
            var firstCameraId = InsertCamera("start");
            var secondCameraId = InsertCamera("end");
            var plates = new ReadLicensePlateRepository();
            var violations = new SpeedViolationRepository();
            var readDate = new DateTime(2026, 12, 28, 10, 0, 0);
            int Read(int cameraId, int seconds, LicensePlateStatus status) => plates.InsertAndReturnId<int>(new ReadLicensePlate { CameraId = cameraId, LicensePlate = "ABC123", ReadDate = readDate.AddSeconds(seconds), Status = status, Image = new byte[] { 1 } });
            var first = Read(firstCameraId, 0, LicensePlateStatus.Wanted);
            var second = Read(secondCameraId, 36, LicensePlateStatus.NotWanted);

            var id = violations.InsertAndReturnId<int>(new SpeedViolation { FirstReadLicensePlateId = first, SecondReadLicensePlateId = second, DistanceInMeters = 1000, SpeedLimit = 50 });

            var violation = violations.SelectAll().Single(item => item.Id == id);
            using (Assert.EnterMultipleScope())
            {
                Assert.That((violation.LicensePlate, violation.FirstCameraId, violation.SecondCameraId), Is.EqualTo(("ABC123", firstCameraId, secondCameraId)));
                Assert.That((violation.FirstReadDate, violation.SecondReadDate), Is.EqualTo((readDate, readDate.AddSeconds(36))));
                Assert.That(violation.AverageSpeed, Is.EqualTo(100).Within(0.01));
            }

            violations.Delete(id);

            Assert.That((violations.Select(id), plates.Select(first)?.Id, plates.Select(second)?.Id), Is.EqualTo(((SpeedViolation)null, (int?)first, (int?)null)));
            Assert.That(Scalar($"SELECT COUNT(*) FROM SavedImages WHERE CameraId IN ({firstCameraId}, {secondCameraId})"), Is.EqualTo(1));
        }

        [Test]
        public void EverySeenLicensePlateIsFoundUntilItIsTooOldOrItsCameraIsDeleted()
        {
            var cameras = new[] { InsertCamera("gate"), InsertCamera("bridge"), InsertCamera("not permitted") };
            var repository = new SeenLicensePlateRepository();
            var now = new DateTime(2026, 12, 28, 10, 0, 0);
            void See(int camera, string plate, int daysAgo) => repository.Insert(new SeenLicensePlate { CameraId = cameras[camera], LicensePlate = plate, SeenDate = now.AddDays(-daysAgo), Confidence = 97, Status = LicensePlateStatus.MayBeWanted });
            string Find(string part, int maxRows = 10) => String.Join(" ", repository.Find(part, cameras.Take(2), maxRows).Select(plate => plate.LicensePlate));
            repository.DeleteAll();
            See(0, "ABC123", 8);
            See(1, "XYZ123", 6);
            See(0, "ABC999", 0);
            See(2, "ABC000", 0);

            using (Assert.EnterMultipleScope())
            {
                Assert.That((Find(null), Find("123"), Find("abc"), Find(String.Empty, 1), Find("%")), Is.EqualTo(("ABC999 XYZ123 ABC123", "XYZ123 ABC123", "ABC999 ABC123", "ABC999", "")));
                var newest = repository.Find("ABC999", cameras, 10).Single();
                Assert.That((newest.CameraId, newest.SeenDate, newest.Confidence, newest.Status), Is.EqualTo((cameras[0], now, 97, LicensePlateStatus.MayBeWanted)));
                Assert.That(repository.Find(null, Array.Empty<int>(), 10), Is.Empty, "a user who may not watch any camera");
            }

            repository.DeleteBefore(now.AddDays(-7));
            Assert.That(Find(null), Is.EqualTo("ABC999 XYZ123"));

            new CameraRepository().Delete(cameras[0]);
            Assert.That(Find(null), Is.EqualTo("XYZ123"));

            repository.DeleteAll();
            Assert.That(Scalar("SELECT COUNT(*) FROM SeenLicensePlates"), Is.Zero);
        }

        [Test]
        public void TheRoadSectionsOfADeletedCameraAreDeleted()
        {
            var cameras = new[] { InsertCamera("start"), InsertCamera("middle"), InsertCamera("end") };
            var sections = new RoadSectionRepository();
            var deleted = sections.InsertAndReturnId<int>(new RoadSection { FirstCameraId = cameras[0], SecondCameraId = cameras[1], DistanceInMeters = 500, SpeedLimit = 50 });
            var kept = sections.InsertAndReturnId<int>(new RoadSection { FirstCameraId = cameras[1], SecondCameraId = cameras[2], DistanceInMeters = 500, SpeedLimit = 50 });
            var section = sections.Select(kept);
            section.SpeedLimit = 90;
            sections.Update(section);

            new CameraRepository().Delete(cameras[0]);

            Assert.That(sections.SelectAll().Where(item => item.Id == deleted || item.Id == kept).Select(item => (item.Id, item.SpeedLimit)), Is.EqualTo(new[] { (kept, 90) }));
        }

        [Test]
        public void DeletingTheCamerasOfAServerKeepsTheOthers()
        {
            var cameraId = InsertCamera("camera");
            InsertCameraFunction(cameraId);
            var otherServerId = InsertVideoServer("other server");
            var otherCameraId = InsertCamera("other camera", otherServerId);
            InsertCameraFunction(otherCameraId);
            Execute($"UPDATE Cameras SET PartnerCameraId = {cameraId} WHERE Id = {otherCameraId}");

            new CameraRepository().DeleteCamerasOfVideoServer(videoServerId);

            AssertOnlyTheOtherCameraRemains(otherCameraId);
        }

        [Test]
        public void DeletingAVideoServerDeletesItsCamerasWithTheirFunctions()
        {
            var cameraId = InsertCamera("camera");
            InsertCameraFunction(cameraId);
            var otherServerId = InsertVideoServer("other server");
            var otherCameraId = InsertCamera("other camera", otherServerId);
            InsertCameraFunction(otherCameraId);
            Execute($"UPDATE Cameras SET PartnerCameraId = {cameraId} WHERE Id = {otherCameraId}");

            new VideoServerRepository().Delete(videoServerId);

            Assert.That(Scalar($"SELECT COUNT(*) FROM VideoServers WHERE Id = {videoServerId}"), Is.Zero);
            AssertOnlyTheOtherCameraRemains(otherCameraId);
        }

        [Test]
        public void DeletedUserWithLogEntriesBecomesInactive()
        {
            var repository = new UserRepository();
            var userId = InsertUser("with log");
            Execute($"INSERT INTO Logs (UserId, Date) VALUES ({userId}, GETDATE())");
            Assert.That(repository.Login("with log", "password")?.Id, Is.EqualTo(userId));

            repository.Delete(userId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(repository.SelectAll().Any(user => user.Id == userId), Is.False);
                Assert.That(repository.SelectAllWithInactive().Single(user => user.Id == userId).Active, Is.False);
                Assert.That(repository.Login("with log", "password"), Is.Null);
                Assert.That(Scalar($"SELECT COUNT(*) FROM Logs WHERE UserId = {userId}"), Is.EqualTo(1));
            }
        }

        [Test]
        public void ModifyingAnInactiveUserDoesNotActivateIt()
        {
            var repository = new UserRepository();
            var userId = InsertUser("modified");
            Execute($"INSERT INTO InputOutputPortLogs (UserId, DeviceId, Date, PortNumber, State) VALUES ({userId}, 1, GETDATE(), 1, 1)");
            repository.Delete(userId);

            repository.Update(new User { Id = userId, FullName = "new name" });

            Assert.That(repository.Select(userId).Active, Is.False);
        }

        [Test]
        public void DeletedUserWithoutLogEntriesIsRemoved()
        {
            var repository = new UserRepository();
            var userId = InsertUser("without log");

            repository.Delete(userId);

            Assert.That(repository.SelectAllWithInactive().Any(user => user.Id == userId), Is.False);
        }

        [Test]
        public void GeneralOptionsSurviveTheDeletionOfTheirUser()
        {
            Execute("SET IDENTITY_INSERT Users ON; INSERT INTO Users (Id, NeededSecondaryLogonPriority, SecondaryLogonPriority) SELECT 1, 0, 0 WHERE NOT EXISTS (SELECT 1 FROM Users WHERE Id = 1); SET IDENTITY_INSERT Users OFF;" +
                "DELETE FROM Logs WHERE UserId = 1; INSERT INTO Options (Name, UserId, TypeId, Value) VALUES ('test', 1, 1, 'value');");

            new UserRepository().Delete(1);

            Assert.That(Scalar("SELECT COUNT(*) FROM Options WHERE Name = 'test' AND UserId = 1"), Is.EqualTo(1));
        }

        [Test]
        public void VideoSourceOfAGridIsStoredAndReleasedWithTheSource()
        {
            var agentId = Scalar("INSERT INTO Agents (ServerIp, AgentPort, VncServerPort) OUTPUT INSERTED.Id VALUES ('10.0.0.1', 1, 1)");
            var videoSourceId = Scalar($"INSERT INTO VideoSources (AgentId, Name, Port) OUTPUT INSERTED.Id VALUES ({agentId}, 'webcam', 1)");
            var gridId = new GridRepository().InsertAndReturnId<int>(new Grid { Name = "grid", Rows = 1, Columns = 1 });
            var repository = new GridCameraRepository();

            repository.Insert(new GridCamera { GridId = gridId, VideoSourceId = videoSourceId, CameraMode = CameraMode.VideoSource });
            Assert.That(repository.SelectWhere(new { GridId = gridId }).Single().VideoSourceId, Is.EqualTo(videoSourceId));

            new VideoSourceRepository().Delete(videoSourceId);
            Assert.That(repository.SelectWhere(new { GridId = gridId }).Single().VideoSourceId, Is.Null);
        }

        [Test]
        public void DeletingAGroupDeletesItsSubgroupsOfEveryLevel()
        {
            var otherGroupId = InsertGroup("other", null);
            var groupId = InsertGroup("group", null);
            var childId = InsertGroup("child", groupId);
            var grandchildId = InsertGroup("grandchild", childId);
            var userId = InsertUser("member of the grandchild");
            var otherUserId = InsertUser("member of the other");
            Execute($"INSERT INTO GroupMembers (GroupId, UserId) VALUES ({grandchildId}, {userId}), ({otherGroupId}, {otherUserId})");

            new GroupRepository().Delete(groupId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Scalar($"SELECT COUNT(*) FROM Groups WHERE Id IN ({groupId}, {childId}, {grandchildId})"), Is.Zero);
                Assert.That(Scalar($"SELECT COUNT(*) FROM Groups WHERE Id = {otherGroupId}"), Is.EqualTo(1));
                Assert.That(Scalar($"SELECT NeededSecondaryLogonPriority FROM Users WHERE Id = {userId}"), Is.EqualTo(100));
                Assert.That(Scalar($"SELECT NeededSecondaryLogonPriority FROM Users WHERE Id = {otherUserId}"), Is.Zero);
            }
        }

        [Test]
        public void DeletingAnAgentDeletesItsVideoSources()
        {
            var repository = new AgentRepository();
            var agentId = repository.InsertAndReturnId<int>(new Agent { ServerIp = "10.0.0.2", AgentPort = 1, VncServerPort = 1 });
            var videoSourceId = new VideoSourceRepository().InsertAndReturnId<int>(new VideoSource { AgentId = agentId, Name = "webcam", Port = 1 });
            var cameraId = InsertCamera("camera of the agent");
            Execute($"UPDATE Cameras SET VideoSourceId = {videoSourceId} WHERE Id = {cameraId}");

            repository.Delete(agentId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(repository.Select(agentId), Is.Null);
                Assert.That(Scalar($"SELECT COUNT(*) FROM VideoSources WHERE Id = {videoSourceId}"), Is.Zero);
                Assert.That(Scalar($"SELECT COUNT(*) FROM Cameras WHERE Id = {cameraId} AND VideoSourceId IS NULL"), Is.EqualTo(1));
            }
        }

        [Test]
        public void EveryFieldOfANewCameraIsStored()
        {
            var repository = new CameraRepository();

            var cameraId = repository.InsertAndReturnId<int>(new Camera
            {
                VideoServerId = videoServerId, CameraName = "complete", Guid = Guid.NewGuid().ToString(), RecorderIndex = 2, Priority = 3, IpAddress = "10.0.0.3",
                StreamUrl = "http://{ip_address}/video", StreamId = 4, FullscreenMode = CameraMode.MortoGraphy, MotionTrigger = 5, MotionTriggerMinimumLength = 6,
                MotionRecording = true, MotionRecordingFolder = "D:\\Images", MotionPopup = false, Manufacturer = "Maginon", RecognizePlates = true, EncryptedUsername = "encrypted user", EncryptedPassword = "encrypted password"
            });

            var camera = repository.Select(cameraId);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(camera.IpAddress, Is.EqualTo("10.0.0.3"));
                Assert.That(camera.StreamUrl, Is.EqualTo("http://{ip_address}/video"));
                Assert.That(camera.FullscreenMode, Is.EqualTo(CameraMode.MortoGraphy));
                Assert.That((camera.RecorderIndex, camera.Priority, camera.StreamId, camera.MotionTrigger, camera.MotionTriggerMinimumLength), Is.EqualTo((2, 3, 4, 5, 6)));
                Assert.That((camera.MotionRecording, camera.MotionRecordingFolder, camera.MotionPopup), Is.EqualTo((true, "D:\\Images", false)));
                Assert.That(camera.Manufacturer, Is.EqualTo("Maginon"));
                Assert.That(camera.RecognizePlates, Is.True);
                Assert.That(camera.EncryptedPassword, Is.EqualTo("encrypted password"));
                Assert.That(camera.PermissionCamera, Is.Positive);
            }

            camera.Manufacturer = "Foscam";
            camera.RecognizePlates = false;
            repository.Update(camera);
            var updated = repository.Select(cameraId);
            Assert.That((updated.Manufacturer, updated.RecognizePlates), Is.EqualTo(("Foscam", false)));
        }

        [Test]
        public void AMigrationCanBeRenamedAndDeleted()
        {
            var repository = new MigrationRepository();
            var id = repository.InsertAndReturnId<int>(new Migration { Name = "first" });

            repository.Update(new Migration { Id = id, Name = "renamed" });
            Assert.That(repository.Select(id).Name, Is.EqualTo("renamed"));

            repository.Delete(id);
            Assert.That(repository.Select(id), Is.Null);
        }

        [Test]
        public void AnInputOutputPortAndItsRuleAreStored()
        {
            var portRepository = new InputOutputPortRepository();
            var portId = portRepository.InsertAndReturnId<int>(new InputOutputPort { DeviceId = 1, PortNumber = 5, Name = "relay", FriendlyName = "Gate" });
            var port = portRepository.Select(portId);
            port.PortNumber = 6;
            portRepository.Update(port);

            var userEventId = Scalar("INSERT INTO UserEvents (Name) OUTPUT INSERTED.Id VALUES ('alarm')");
            var ruleRepository = new InputOutputPortRuleRepository();
            var ruleId = ruleRepository.InsertAndReturnId<int>(new InputOutputPortRule { DeviceId = 1, PortNumber = 6, UserEventId = userEventId, ZeroSignalled = true });

            var rule = ruleRepository.Select(ruleId);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(portRepository.Select(portId).PortNumber, Is.EqualTo(6));
                Assert.That((rule.PortNumber, rule.UserEventId, rule.OperationId, rule.ZeroSignalled), Is.EqualTo((6, (int?)userEventId, (int?)null, true)));
            }
        }

        [Test]
        public void AProcessOfATemplateCanBeModifiedAndDeleted()
        {
            var templateId = new TemplateRepository().InsertAndReturnId<int>(new Template { TemplateName = "template" });
            var repository = new TemplateProcessRepository();
            var id = repository.InsertAndReturnId<int>(new TemplateProcess { TemplateId = templateId, ProcessName = "Sequence.exe", ProcessParameters = "1" });

            repository.Update(new TemplateProcess { Id = id, TemplateId = templateId, ProcessName = "Sequence.exe", ProcessParameters = "2" });
            Assert.That(repository.Select(id).ProcessParameters, Is.EqualTo("2"));

            repository.Delete(id);
            Assert.That(repository.Select(id), Is.Null);
        }

        [Test]
        public void TheModelOfAMapIsStoredSeparatelyFromItsOtherFields()
        {
            var repository = new MapRepository();
            var model = Enumerable.Range(0, 100000).Select(i => (byte)i).ToArray();
            var id = repository.InsertAndReturnId<int>(new Map { Name = "3D", Comment = "", ViewMode = MapViewMode.Model });
            Assert.That(repository.Select(id).HasModel, Is.False);

            repository.UpdateModel(id, model);
            repository.Update(new Map { Id = id, Name = "3D changed", Comment = "", ViewMode = MapViewMode.Picture });

            using (Assert.EnterMultipleScope())
            {
                Assert.That(repository.SelectModel(id), Is.EqualTo(model), "saving the map does not change its model");
                Assert.That(repository.SelectAll().Single(map => map.Id == id), Has.Property(nameof(Map.HasModel)).True.And.Property(nameof(Map.ViewMode)).EqualTo(MapViewMode.Picture));
            }

            repository.UpdateModel(id, null);
            Assert.That(repository.SelectModel(id), Is.Null);
        }

        [Test]
        public void ThePlaceOfAnObjectOnTheModelIsStored()
        {
            var repository = new ActionObjectRepository();
            var id = repository.InsertAndReturnId<int>(new ActionObject { Comment = "", ShowPicture = true, PositionX = -1.25, PositionY = 0, PositionZ = 1e6 });

            var mapObject = repository.Select(id);
            using (Assert.EnterMultipleScope())
            {
                Assert.That((mapObject.ShowPicture, mapObject.PositionX, mapObject.PositionY, mapObject.PositionZ), Is.EqualTo((true, (double?)-1.25, (double?)0, (double?)1e6)));
            }

            repository.Update(new ActionObject { Id = id, Comment = "" });
            mapObject = repository.Select(id);
            Assert.That((mapObject.ShowPicture, mapObject.PositionX), Is.EqualTo((false, (double?)null)));
        }

        [Test]
        public void TheLinkOfAMapIsFoundAndDeletedByItsKey()
        {
            var mapId = Scalar("INSERT INTO Maps (Comment, Name, OriginalWidth, OriginalHeight) OUTPUT INSERTED.Id VALUES ('', 'map', 1, 1)");
            var firstId = new ActionObjectRepository().InsertAndReturnId<int>(new ActionObject { Comment = "" });
            var secondId = new ActionObjectRepository().InsertAndReturnId<int>(new ActionObject { Comment = "" });
            var repository = new MapActionObjectRepository();
            repository.Insert(new MapActionObject { MapId = mapId, ActionObjectId = firstId });
            repository.Insert(new MapActionObject { MapId = mapId, ActionObjectId = secondId });

            var key = new MapActionObject { MapId = mapId, ActionObjectId = firstId };
            Assert.That(repository.SelectByKey(key)?.ActionObjectId, Is.EqualTo(firstId));
            repository.DeleteByKey(key);

            Assert.That(repository.SelectByKey(key), Is.Null);
            Assert.That(Scalar($"SELECT COUNT(*) FROM MapActionObjects WHERE MapId = {mapId}"), Is.EqualTo(1));
        }

        private static int InsertGroup(string name, int? parentGroupId)
        {
            return new GroupRepository().InsertAndReturnId<int>(new Database.Models.Group { Name = name, ParentGroupId = parentGroupId });
        }

        private static void AssertOnlyTheOtherCameraRemains(int otherCameraId)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Scalar("SELECT COUNT(*) FROM Cameras WHERE CameraName = 'camera'"), Is.Zero);
                Assert.That(Scalar($"SELECT COUNT(*) FROM Cameras WHERE Id = {otherCameraId} AND PartnerCameraId IS NULL"), Is.EqualTo(1));
                Assert.That(Scalar($"SELECT COUNT(*) FROM CameraFunctions WHERE CameraId = {otherCameraId}"), Is.EqualTo(1));
            }
        }

        private static int InsertVideoServer(string hostname)
        {
            return Scalar($"INSERT INTO VideoServers (Hostname, IpAddress) OUTPUT INSERTED.Id VALUES ('{hostname}', '10.0.0.1')");
        }

        private int InsertCamera(string name, int? serverId = null)
        {
            return Scalar($"INSERT INTO Cameras (VideoServerId, RecorderIndex, CameraName, Guid) OUTPUT INSERTED.Id VALUES ({serverId ?? videoServerId}, 0, '{name}', NEWID())");
        }

        private static void InsertCameraFunction(int cameraId)
        {
            Execute($"INSERT INTO CameraFunctions (CameraId, FunctionId, FunctionCallback) VALUES ({cameraId}, 1, 'http://camera')");
        }

        private static int InsertUser(string name)
        {
            return Scalar($"INSERT INTO Credentials (EncryptedUsername, EncryptedPassword, CredentialType) VALUES ('{name}', 'password', 1);" +
                "INSERT INTO Users (LoginCredentialsId, NeededSecondaryLogonPriority, SecondaryLogonPriority) OUTPUT INSERTED.Id VALUES (SCOPE_IDENTITY(), 0, 0)");
        }

        /// <summary>Only the tables of CreateTables.sql; the foreign keys first, because the tables refer to each other.</summary>
        private static void DropTables()
        {
            string script;
            using (var reader = new StreamReader(typeof(CameraRepository).Assembly.GetManifestResourceStream("Database.Scripts.Setup.CreateTables.sql")))
            {
                script = reader.ReadToEnd();
            }

            var tables = Regex.Matches(script, @"CREATE TABLE (\w+)").Select(match => match.Groups[1].Value).ToList();
            var names = String.Join(", ", tables.Select(table => $"'{table}'"));
            Execute($"""
                DECLARE @sql NVARCHAR(MAX) = N'';
                SELECT @sql += N'ALTER TABLE ' + QUOTENAME(OBJECT_NAME(parent_object_id)) + N' DROP CONSTRAINT ' + QUOTENAME(name) + N';'
                FROM sys.foreign_keys WHERE OBJECT_NAME(parent_object_id) IN ({names});
                EXEC sp_executesql @sql;
                """);
            Execute(String.Concat(tables.Select(table => $"DROP TABLE IF EXISTS {table};")));
        }

        private static void Execute(string sql)
        {
            using var connection = new SqlConnection(ConnectionString);
            connection.Open();
            using var command = new SqlCommand(sql, connection);
            command.ExecuteNonQuery();
        }

        private static int Scalar(string sql)
        {
            using var connection = new SqlConnection(ConnectionString);
            connection.Open();
            using var command = new SqlCommand(sql, connection);
            return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
