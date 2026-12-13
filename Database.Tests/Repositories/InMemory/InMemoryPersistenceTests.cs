using Database.Enums;
using Database.Models;
using Database.Repositories.InMemory;
using Database.Services.PasswordHashers;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace Database.Tests.Repositories.InMemory
{
    [TestFixture]
    public class InMemoryPersistenceTests
    {
        private string directory;
        private string file;

        [SetUp]
        public void SetUp()
        {
            InMemoryStore.Reset();
            directory = Path.Combine(Path.GetTempPath(), "LiveViewPersistenceTests", Guid.NewGuid().ToString("N"));
            file = Path.Combine(directory, "cameras.json");
            InMemoryPersistence.Enable(file);
        }

        [TearDown]
        public void TearDown()
        {
            InMemoryPersistence.Disable();
            InMemoryStore.Reset();
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }

        [Test]
        public void CamerasAreWrittenToFileAndLoadedBack()
        {
            var serverId = new InMemoryVideoServerRepository().InsertAndReturnId<int>(new VideoServer { Hostname = "server", IpAddress = "10.0.0.1" });
            var cameras = new InMemoryCameraRepository();
            var cameraId = cameras.InsertAndReturnId<int>(new Camera
            {
                VideoServerId = serverId,
                CameraName = "Entrance",
                IpAddress = "10.0.0.2",
                EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt("operator"),
                StreamUrl = "rtsp://10.0.0.2/stream"
            });
            new InMemoryCameraPermissionRepository().Insert(new CameraPermission { CameraId = cameraId, GroupId = 2, UserEventId = 1 });
            new InMemoryCameraFunctionRepository().Insert(new CameraFunction { CameraId = cameraId, FunctionCallback = "http://10.0.0.2/zoom" });

            InMemoryStore.Reset();
            InMemoryPersistence.Load();

            var camera = cameras.Select(cameraId);
            Assert.That(camera.CameraName, Is.EqualTo("Entrance"));
            Assert.That(camera.StreamUrl, Is.EqualTo("rtsp://10.0.0.2/stream"));
            Assert.That(camera.Username, Is.EqualTo("operator"));
            Assert.That(camera.ServerDisplayName, Is.EqualTo("server"));
            Assert.That(new InMemoryVideoServerRepository().SelectAll().Single().IpAddress, Is.EqualTo("10.0.0.1"));
            Assert.That(new InMemoryCameraPermissionRepository().SelectAll().Single().CameraId, Is.EqualTo(cameraId));
            Assert.That(new InMemoryCameraFunctionRepository().SelectAll().Single().FunctionCallback, Is.EqualTo("http://10.0.0.2/zoom"));
        }

        [Test]
        public void IdentityContinuesAfterTheLoadedRows()
        {
            var cameras = new InMemoryCameraRepository();
            cameras.Insert(new Camera { CameraName = "first" });
            cameras.Insert(new Camera { CameraName = "second" });

            InMemoryStore.Reset();
            InMemoryPersistence.Load();
            var newId = cameras.InsertAndReturnId<int>(new Camera { CameraName = "third" });

            Assert.That(newId, Is.EqualTo(3));
            Assert.That(cameras.Select(newId).PermissionCamera, Is.EqualTo(3));
        }

        [Test]
        public void UpdateAndDeleteAreWrittenToFile()
        {
            var cameras = new InMemoryCameraRepository();
            var keptId = cameras.InsertAndReturnId<int>(new Camera { CameraName = "kept" });
            var deletedId = cameras.InsertAndReturnId<int>(new Camera { CameraName = "deleted" });
            var kept = cameras.Select(keptId);
            kept.CameraName = "renamed";
            cameras.Update(kept);
            cameras.Delete(deletedId);

            InMemoryStore.Reset();
            InMemoryPersistence.Load();

            Assert.That(cameras.SelectAll().Select(camera => camera.CameraName), Is.EqualTo(new[] { "renamed" }));
        }

        [Test]
        public void DeletingVideoServerRemovesItsCamerasFromFile()
        {
            var servers = new InMemoryVideoServerRepository();
            var serverId = servers.InsertAndReturnId<int>(new VideoServer { Hostname = "server" });
            var cameraId = new InMemoryCameraRepository().InsertAndReturnId<int>(new Camera { VideoServerId = serverId, CameraName = "camera" });
            new InMemoryCameraPermissionRepository().Insert(new CameraPermission { CameraId = cameraId, GroupId = 2, UserEventId = 1 });

            servers.Delete(serverId);
            InMemoryStore.Reset();
            InMemoryPersistence.Load();

            Assert.That(servers.SelectAll(), Is.Empty);
            Assert.That(new InMemoryCameraRepository().SelectAll(), Is.Empty);
            Assert.That(new InMemoryCameraPermissionRepository().SelectAll(), Is.Empty);
        }

        [Test]
        public void FileDoesNotContainComputedOrJoinedColumns()
        {
            // The decrypted Username/WinUser properties are computed from the encrypted columns, only the encrypted ones may be stored.
            var serverId = new InMemoryVideoServerRepository().InsertAndReturnId<int>(new VideoServer
            {
                Hostname = "server",
                EncryptedUsername = VideoServerPasswordCryptor.UsernameEncrypt("serveruser"),
                EncryptedPassword = VideoServerPasswordCryptor.PasswordEncrypt("serverpass")
            });
            new InMemoryCameraRepository().Insert(new Camera
            {
                VideoServerId = serverId,
                EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt("camerauser")
            });

            var json = File.ReadAllText(file);

            Assert.That(json, Does.Not.Contain("\"Username\""));
            Assert.That(json, Does.Not.Contain("\"WinUser\""));
            Assert.That(json, Does.Not.Contain("ServerEncryptedPassword"));
            Assert.That(json, Does.Contain("\"EncryptedUsername\""));
        }

        [Test]
        public void UnreadableFileIsKeptAsideAndLoadingContinues()
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(file, "{ this is not json");

            Assert.DoesNotThrow(InMemoryPersistence.Load);

            Assert.That(File.Exists(file + ".corrupt"), Is.True);
            Assert.That(new InMemoryCameraRepository().SelectAll(), Is.Empty);
        }

        [Test]
        public void NothingIsWrittenWhenPersistenceIsDisabled()
        {
            InMemoryPersistence.Disable();

            new InMemoryCameraRepository().Insert(new Camera { CameraName = "temporary" });

            Assert.That(File.Exists(file), Is.False);
        }

        [Test]
        public void OtherTablesAreNotWrittenToFile()
        {
            new InMemoryGridRepository().Insert(new Grid { Name = "grid" });

            Assert.That(File.Exists(file), Is.False);
        }

        [Test]
        public void SeedAfterRestartKeepsSavedServersAndCamerasWithoutDuplicatingLocalhost()
        {
            InMemoryDataSeeder.Seed();
            var cameras = new InMemoryCameraRepository();
            var localhostId = new InMemoryVideoServerRepository().SelectAll().Single().Id;
            cameras.Insert(new Camera { VideoServerId = localhostId, CameraName = "saved" });

            InMemoryStore.Reset();
            InMemoryDataSeeder.Seed();

            var servers = new InMemoryVideoServerRepository().SelectAll();
            Assert.That(servers.Select(server => server.Hostname), Is.EqualTo(new[] { "localhost" }));
            Assert.That(cameras.SelectAll().Select(camera => camera.CameraName), Is.EqualTo(new[] { "saved" }));
        }

        [Test]
        public void OptionsWindowPositionsAndDisplaySettingsAreWrittenToFileAndLoadedBack()
        {
            var generalOptions = new InMemoryGeneralOptionsRepository();
            generalOptions.Set(Setting.ShowOnFullscreenDisplayWhenOpenedFromControlCenter, true);
            generalOptions.Set(Setting.ShowOnFullscreenDisplayWhenOpenedFromControlCenter, false);
            generalOptions.Insert(new GeneralOption { Name = "ControlCenter_X", Value = "10", TypeId = OptionType.Int32 });
            generalOptions.Update(new GeneralOption { Name = "ControlCenter_X", Value = "250", TypeId = OptionType.Int32 });
            new InMemoryPersonalOptionsRepository().Set(Setting.VideoServerIdentifierNone, 1, true);
            var displays = new InMemoryDisplayRepository();
            displays.Insert(new Display { Id = 5, SziltechId = "M-5" });
            displays.Update(new Display { Id = 5, SziltechId = "M-5", Fullscreen = true, CanShowSequence = false });

            InMemoryStore.Reset();
            InMemoryPersistence.Load();

            Assert.That(generalOptions.Get(Setting.ShowOnFullscreenDisplayWhenOpenedFromControlCenter, true), Is.False);
            Assert.That(generalOptions.Select("ControlCenter_X").Value, Is.EqualTo("250"));
            Assert.That(new InMemoryPersonalOptionsRepository().Get<bool>(Setting.VideoServerIdentifierNone, 1), Is.True);
            var display = displays.GetFullscreenDisplay();
            Assert.That(display.Id, Is.EqualTo(5));
            Assert.That(display.CanShowSequence, Is.False);
        }

        [Test]
        public void ReadOnlyStorageLoadsSavedCamerasButNeverWritesTheFile()
        {
            var cameras = new InMemoryCameraRepository();
            cameras.Insert(new Camera { CameraName = "saved by LiveView" });
            var savedContent = File.ReadAllText(file);

            // A child application (CameraApp) of an in-memory LiveView.
            InMemoryStore.Reset();
            InMemoryPersistence.Enable(file, readOnly: true);
            InMemoryDataSeeder.Seed();
            cameras.Insert(new Camera { CameraName = "changed by the child" });
            new InMemoryCameraPermissionRepository().Insert(new CameraPermission { CameraId = 1, GroupId = 2, UserEventId = 1 });

            Assert.That(cameras.SelectAll().Select(camera => camera.CameraName), Does.Contain("saved by LiveView"));
            Assert.That(File.ReadAllText(file), Is.EqualTo(savedContent));
        }
    }
}
