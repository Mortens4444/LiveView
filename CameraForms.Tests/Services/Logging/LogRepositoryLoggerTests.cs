using Database.Models;
using Database.Repositories.InMemory;
using LiveView.Core.Services.Logging;
using LiveView.Recording.Logging;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;

namespace CameraForms.Tests.Services.Logging
{
    [TestFixture]
    public class LogRepositoryLoggerTests
    {
        private InMemoryLogRepository logRepository;
        private PermissionManager<User> permissionManager;
        private LogRepositoryLogger logger;

        [SetUp]
        public void SetUp()
        {
            logRepository = new InMemoryLogRepository();
            logRepository.DeleteAll(); // The in-memory storage is shared by the repository instances.
            permissionManager = new PermissionManager<User>();
            logger = new LogRepositoryLogger(permissionManager, logRepository, "Test");
        }

        [Test]
        public void TheExceptionStartsInANewLineAfterTheMessage()
        {
            var exception = GetThrownException();

            logger.LogError(exception, "Agent connection failed.");

            Assert.That(GetLoggedText(), Is.EqualTo($"Agent connection failed.{Environment.NewLine}{exception}"));
        }

        [Test]
        public void TheStackTraceNamesTheClassAndTheInnerExceptionIsLogged()
        {
            logger.LogError(GetThrownException(), "Failed.");

            var text = GetLoggedText();
            Assert.That(text, Does.Contain("System.InvalidOperationException: outer"));
            Assert.That(text, Does.Contain("---> System.ArgumentException: inner"));
            Assert.That(text, Does.Contain($"{typeof(LogRepositoryLoggerTests).FullName}.{nameof(ThrowInner)}()"));
        }

        [Test]
        public void TheStackTraceOfALogEntryIsLoggedOnceInTheRepositoryAndInTheFile()
        {
            var folder = Path.Combine(Path.GetTempPath(), "LiveViewLogRepositoryLoggerTests", Guid.NewGuid().ToString("N"));
            try
            {
                using (var fileLog = new FileLoggerProvider(folder, "LiveView", LogServiceProviderFactoryHelper.GetLogEntryMessage))
                {
                    var exception = GetThrownException();
                    var state = new LogEntry { OperationId = 5, OtherInformation = "Cannot save the group." };

                    // The order of LogServiceProviderFactoryHelper: the repository first, then the file, with the same state.
                    logger.Log(LogLevel.Error, default, state, exception, (entry, ex) => String.Empty);
                    fileLog.CreateLogger("Test").Log(LogLevel.Error, default, state, exception, (entry, ex) => String.Empty);

                    var logged = logRepository.SelectAll().Single();
                    Assert.That(logged.OperationId, Is.EqualTo(5));
                    Assert.That(logged.OtherInformation, Is.EqualTo($"Cannot save the group.{Environment.NewLine}{exception}"));
                    Assert.That(File.ReadAllText(fileLog.CurrentFilePath), Does.EndWith($"(operation 5) Cannot save the group.{Environment.NewLine}{exception}{Environment.NewLine}"));
                }
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Test]
        public void OnlyTheExceptionIsLoggedWhenThereIsNoMessage()
        {
            var exception = GetThrownException();

            logger.Log(LogLevel.Error, default, new LogEntry { OtherInformation = String.Empty }, exception, (entry, ex) => String.Empty);

            Assert.That(GetLoggedText(), Is.EqualTo(exception.ToString()));
        }

        [Test]
        public void AMessageWithoutExceptionIsLoggedUnchanged()
        {
            logger.LogInformation("Application started.");

            Assert.That(GetLoggedText(), Is.EqualTo("Application started."));
        }

        [Test]
        public void AnEntryBelongsToTheUserLoggedInWhenItIsLogged()
        {
            logger.LogInformation("Before the login.");
            permissionManager.Login(new Mtf.Permissions.Models.User<User> { Tag = new User { Id = 7 } });
            logger.LogInformation("Logged in.");
            permissionManager.Logout();
            logger.LogInformation("After the logout.");

            var userIds = logRepository.SelectAll().ToDictionary(entry => entry.OtherInformation, entry => entry.UserId);
            Assert.That(userIds["Before the login."], Is.EqualTo(1));
            Assert.That(userIds["Logged in."], Is.EqualTo(7));
            Assert.That(userIds["After the logout."], Is.EqualTo(1));
        }

        private string GetLoggedText() => logRepository.SelectAll().Single().OtherInformation;

        private static Exception GetThrownException()
        {
            try
            {
                try
                {
                    ThrowInner();
                }
                catch (ArgumentException ex)
                {
                    throw new InvalidOperationException("outer", ex);
                }
            }
            catch (InvalidOperationException ex)
            {
                return ex;
            }

            return null;
        }

        private static void ThrowInner() => throw new ArgumentException("inner");
    }
}
