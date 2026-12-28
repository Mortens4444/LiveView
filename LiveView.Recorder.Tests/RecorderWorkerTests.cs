using LiveView.Recording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.IO;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class RecorderWorkerTests
    {
        private string file;
        private RecorderWorker worker;

        [SetUp]
        public void SetUp()
        {
            file = Path.Combine(Path.GetTempPath(), "LiveViewRecorderWorkerTests", Guid.NewGuid().ToString("N"), "recorder.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            worker = new RecorderWorker(NullLogger<RecorderWorker>.Instance, new RecorderPaths { SettingsFile = file });
        }

        [TearDown]
        public void TearDown()
        {
            worker.Dispose();
            Directory.Delete(Path.GetDirectoryName(file), true);
        }

        [TestCase("")]
        [TestCase("null")]
        [TestCase(@"{ ""Port"": 4445 ""Cameras"": [] }")]
        [TestCase(@"{ ""Port"": 0 }")]
        [TestCase(@"{ ""Cameras"": [ { ""Id"": 1 }, { ""Id"": 1 } ] }")]
        public void ASettingsFileThatIsNotValidDoesNotStopTheService(string content)
        {
            File.WriteAllText(file, content);
            Assert.That(worker.TryLoadSettings(), Is.Null);

            File.WriteAllText(file, @"{ ""Port"": 4446 }");
            Assert.That(worker.TryLoadSettings().Port, Is.EqualTo(4446));
        }

        /// <summary>The settings file holds passwords, but the users of the computer may read its folder.</summary>
        [Test]
        public void AChangeOfACameraKeepsTheRestAndThePermissionsOfTheFile()
        {
            File.WriteAllText(file, @"{ ""Port"": 4446, ""MotionRecording"": { ""Folder"": ""D:\\Video"" }, ""Cameras"": [ { ""Id"": 1, ""Password"": ""secret"" } ] }");
            SettingsFileAccess.Restrict(file);
            var permissions = GetPermissions();

            Assert.That(worker.ChangeCamera(1, new RecorderCameraSettings { Record = false }), Is.Null);

            var settings = worker.TryLoadSettings();
            using (Assert.EnterMultipleScope())
            {
                Assert.That((settings.Port, settings.Cameras[0].Record, settings.Cameras[0].Password), Is.EqualTo((4446, false, "secret")));
                Assert.That(GetPermissions(), Is.EqualTo(permissions));
                Assert.That(Directory.GetFiles(Path.GetDirectoryName(file)), Is.EqualTo(new[] { file }), "no temporary file");
            }

            Assert.That(worker.ChangeCamera(2, new RecorderCameraSettings { Record = true, Url = "http://192.0.2.1/video.cgi" }), Is.Null);
            Assert.That(worker.TryLoadSettings().Cameras, Has.Count.EqualTo(2));
        }

        [TestCase(@"{ ""Cameras"": [ { ""Id"": 1, ""Record"": false } ] }", "folder", Description = "It would not be recorded.")]
        [TestCase(@"{ ""Cameras"": [ { ""Id"": 1 ", "not valid JSON")]
        [TestCase(null, "find")]
        public void AChangeThatCannotBeDoneTellsTheReasonAndLeavesTheFileAlone(string content, string reason)
        {
            if (content != null)
            {
                File.WriteAllText(file, content);
            }

            Assert.That(worker.ChangeCamera(1, new RecorderCameraSettings { Record = true }), Does.Contain(reason));
            Assert.That(File.Exists(file) ? File.ReadAllText(file) : null, Is.EqualTo(content));
        }

        private string GetPermissions()
        {
            return OperatingSystem.IsWindows()
                ? new FileInfo(file).GetAccessControl().GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.Access)
                    // Whether Windows computed the inheritance: it changes nothing.
                    .Replace("AI", String.Empty, StringComparison.Ordinal)
                : File.GetUnixFileMode(file).ToString();
        }

        [Test]
        public void AMissingSettingsFileDoesNotStopTheService()
        {
            Assert.That(worker.TryLoadSettings(), Is.Null);
        }
    }
}
