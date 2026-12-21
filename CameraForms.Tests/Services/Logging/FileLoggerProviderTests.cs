using Database.Models;
using LiveView.Core.Services.Logging;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using System;
using System.IO;

namespace CameraForms.Tests.Services.Logging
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
                var logger = provider.CreateLogger("LiveView.Core.Services.MotionRecording.MotionRecordingService");
                logger.LogInformation("Motion recording started.");
                logger.LogError(new InvalidOperationException("disk full"), "Cannot save.");

                var lines = File.ReadAllText(provider.CurrentFilePath);
                Assert.That(Path.GetFileName(provider.CurrentFilePath), Is.EqualTo($"LiveView-{DateTime.Now:yyyy-MM-dd}.log"));
                Assert.That(lines, Does.Contain("[INFO] LiveView.Core.Services.MotionRecording.MotionRecordingService: Motion recording started."));
                Assert.That(lines, Does.Contain("[ERROR]"));
                Assert.That(lines, Does.Contain("Cannot save."));
                Assert.That(lines, Does.Contain("disk full"));
            }
        }

        [Test]
        public void ALogEntryStateIsWrittenWithItsText()
        {
            using (var provider = new FileLoggerProvider(folder, "LiveView"))
            {
                provider.CreateLogger("Main").Log(LogLevel.Information, default, new LogEntry { OperationId = 7, OtherInformation = "Application started." }, null, (state, exception) => state.ToString());

                Assert.That(File.ReadAllText(provider.CurrentFilePath), Does.Contain("(operation 7) Application started."));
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
