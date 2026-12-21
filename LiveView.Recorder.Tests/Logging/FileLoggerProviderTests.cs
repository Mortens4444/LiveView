using LiveView.Recording.Logging;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using System;
using System.IO;

namespace LiveView.Recorder.Tests.Logging
{
    [TestFixture]
    public class FileLoggerProviderTests
    {
        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "LiveViewFileLoggerTests", Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void EntriesAreAppendedToTheFileOfTheDayWithLevelCategoryAndException()
        {
            using (var provider = new FileLoggerProvider(folder, "LiveView"))
            {
                var logger = provider.CreateLogger("LiveView.Recording.MotionRecordingService");
                logger.LogInformation("Motion recording started.");
                logger.LogError(new InvalidOperationException("disk full"), "Cannot save.");

                var lines = File.ReadAllText(provider.CurrentFilePath);
                Assert.That(Path.GetFileName(provider.CurrentFilePath), Is.EqualTo($"LiveView-{DateTime.Now:yyyy-MM-dd}.log"));
                Assert.That(lines, Does.Contain("[INFO] LiveView.Recording.MotionRecordingService: Motion recording started."));
                Assert.That(lines, Does.Contain("[ERROR]"));
                Assert.That(lines, Does.Contain("Cannot save."));
                Assert.That(lines, Does.Contain("disk full"));
            }
        }

        [Test]
        public void TheStateFormatterDescribesTheStatesItKnows()
        {
            using (var provider = new FileLoggerProvider(folder, "LiveView", state => state is int number ? $"(operation {number})" : null))
            {
                var logger = provider.CreateLogger("Main");
                logger.Log(LogLevel.Information, default, 7, null, (state, exception) => "not this");
                logger.LogInformation("Application started.");

                var text = File.ReadAllText(provider.CurrentFilePath);
                Assert.That(text, Does.Contain("Main: (operation 7)"));
                Assert.That(text, Does.Not.Contain("not this"));
                Assert.That(text, Does.Contain("Main: Application started."));
            }
        }

        [Test]
        public void FilesOlderThanTheRetentionAreDeletedAtStart()
        {
            Directory.CreateDirectory(folder);
            var old = Path.Combine(folder, $"LiveView-{DateTime.Now.AddDays(-FileLoggerProvider.RetentionDays):yyyy-MM-dd}.log");
            var kept = Path.Combine(folder, $"LiveView-{DateTime.Now.AddDays(1 - FileLoggerProvider.RetentionDays):yyyy-MM-dd}.log");
            var otherProcess = Path.Combine(folder, $"CameraApp-{DateTime.Now.AddDays(-30):yyyy-MM-dd}.log");
            File.WriteAllText(old, "old");
            File.WriteAllText(kept, "kept");
            File.WriteAllText(otherProcess, "other");

            using (new FileLoggerProvider(folder, "LiveView"))
            {
                Assert.That(File.Exists(old), Is.False);
                Assert.That(File.Exists(kept), Is.True);
                Assert.That(File.Exists(otherProcess), Is.True, "Only the files of its own process are deleted.");
            }
        }
    }
}
