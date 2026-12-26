using Database.Models;
using Database.Repositories.InMemory;
using LiveView.Core.Services.Logging;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;
using NUnit.Framework;
using System;
using System.Linq;

namespace CameraForms.Tests.Services.Logging
{
    [TestFixture]
    public class ExceptionHandlerLoggerTests
    {
        private InMemoryLogRepository logRepository;
        private ExceptionHandlerLogger logger;

        [SetUp]
        public void SetUp()
        {
            logRepository = new InMemoryLogRepository();
            logRepository.DeleteAll(); // The in-memory storage is shared by the repository instances.
            logger = new ExceptionHandlerLogger(new LogRepositoryLogger(new PermissionManager<User>(), logRepository, "Test"));
        }

        [TestCase("LiveView, Version=2.0.0.0, Culture=neutral, PublicKeyToken=null cannot load assembly: LiveView.resources, Version=2.0.0.0, Culture=en-GB, PublicKeyToken=null")]
        [TestCase("LiveView cannot load assembly: System.Windows.Forms.resources")]
        public void AMissingSatelliteAssemblyIsNotLogged(string message)
        {
            logger.LogError(message);

            Assert.That(logRepository.SelectAll(), Is.Empty);
        }

        [TestCase("LiveView cannot load assembly: Mtf.Joystick, Version=2.0.15.0, Culture=neutral, PublicKeyToken=null")]
        [TestCase("LiveView cannot load assembly: My.resources.Tools, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null")]
        public void AMissingAssemblyIsLogged(string message)
        {
            logger.LogError(message);

            Assert.That(logRepository.SelectAll().Single().OtherInformation, Is.EqualTo(message));
        }

        [Test]
        public void AnExceptionIsAlwaysLogged()
        {
            var exception = new InvalidOperationException("LiveView cannot load assembly: LiveView.resources, Version=2.0.0.0");

            logger.LogError(exception, "Unhandled exception");

            Assert.That(logRepository.SelectAll().Single().OtherInformation, Does.Contain(exception.Message));
        }
    }
}
