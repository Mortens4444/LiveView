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

        [Test]
        public void AMissingSettingsFileDoesNotStopTheService()
        {
            Assert.That(worker.TryLoadSettings(), Is.Null);
        }
    }
}
