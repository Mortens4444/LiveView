using LiveView.Core.Enums;
using LiveView.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.IO;

namespace LiveView.Tests.Services
{
    /// <summary>The programs started here have no window and stop by themselves.</summary>
    [TestFixture]
    [NonParallelizable]
    public class CompanionProgramTests
    {
        private const int TimeoutInMs = 20000;
        private const string ConnectionString = "Server=test;Database=LiveView";

        [Test]
        public void AMissingProgramFails()
        {
            var program = new CompanionProgram("test");

            Assert.That(() => program.Start(new ProcessStartInfo(@"C:\no such folder\test.exe"), () => true, NullLogger.Instance), Throws.TypeOf<FileNotFoundException>());
            using (Assert.EnterMultipleScope())
            {
                Assert.That(program.State, Is.EqualTo(CompanionProgramState.Failed));
                Assert.That(program.Error, Does.Contain("test.exe"));
            }
        }

        [Test]
        public void TheReasonIsKeptWhenTheProgramStopsBeforeItIsAvailable()
        {
            var program = new CompanionProgram("test");
            var changes = 0;
            program.StateChanged += (sender, e) => changes++;

            program.Start(CreateStartInfo("cmd.exe", "/c echo the port is in use>&2 & exit 3"), () => false, NullLogger.Instance);

            Assert.That(() => program.State, Is.EqualTo(CompanionProgramState.Failed).After(TimeoutInMs, 50));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(program.Error, Is.EqualTo("the port is in use"));
                Assert.That(() => changes, Is.EqualTo(2).After(TimeoutInMs, 50), "starting and failed");
            }
        }

        [Test]
        public void AnAvailableProgramRunsUntilItStops()
        {
            var program = new CompanionProgram("test");
            Assert.That(program.State, Is.EqualTo(CompanionProgramState.NotStarted));

            program.Start(CreateStartInfo("ping.exe", "-n 3 127.0.0.1"), () => true, NullLogger.Instance);

            Assert.That(program.State, Is.EqualTo(CompanionProgramState.Running));
            Assert.That(() => program.State, Is.EqualTo(CompanionProgramState.Failed).After(TimeoutInMs, 50));
            Assert.That(program.Error, Is.EqualTo("Exit code: 0"));
        }

        [Test]
        public void StoppingItIsNotAnError()
        {
            var program = new CompanionProgram("test");
            program.Stop();
            program.Start(CreateStartInfo("ping.exe", "-n 60 127.0.0.1"), () => true, NullLogger.Instance);

            var watch = Stopwatch.StartNew();
            program.Stop();
            Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(4)));
            Assert.That(() => program.State, Is.EqualTo(CompanionProgramState.NotStarted).After(500));

            // The end of the process is reported on another thread while it is being stopped.
            for (var i = 0; i < 20; i++)
            {
                program.Start(CreateStartInfo("ping.exe", "-n 60 127.0.0.1"), () => true, NullLogger.Instance);
                Assert.That(program.State, Is.EqualTo(CompanionProgramState.Running));
                Assert.That(program.Stop, Throws.Nothing);
            }
        }

        [Test]
        public void TheAgentGetsTheAddressAndTheDatabaseOfLiveView()
        {
            var startInfo = LocalAgent.CreateStartInfo(@"C:\LiveView", 4445, ConnectionString, "password", "screen password", false, false);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(startInfo.FileName, Is.EqualTo(@"C:\LiveView\LiveView.Agent.exe"));
                Assert.That(startInfo.CreateNoWindow, Is.True);
                Assert.That(startInfo.Environment[LocalAgent.StartedByLiveViewVariable], Is.EqualTo("1"));
                Assert.That(startInfo.Environment[LocalAgent.ConnectionStringVariable], Is.EqualTo(ConnectionString));
                Assert.That(startInfo.Environment["LiveView.Server.IpAddress"], Is.EqualTo("127.0.0.1"));
                Assert.That(startInfo.Environment["LiveView.Server.ListenerPort"], Is.EqualTo("4445"));
                Assert.That(startInfo.Environment["LiveView.Agent.CameraStreamPassword"], Is.EqualTo("password"));
                Assert.That(startInfo.Environment["ScreenCameras.Password"], Is.EqualTo("screen password"));
                Assert.That(startInfo.Environment["ScreenCameras.Microphone"], Is.EqualTo("False"), "also when it is on in its configuration file");
                Assert.That(LocalAgent.CreateStartInfo(@"C:\LiveView", 4445, ConnectionString, "password", String.Empty, true, false).Environment["ScreenCameras.Microphone"], Is.EqualTo("True"));
                Assert.That(startInfo.Environment["ImageCaptureServer.Compress"], Is.EqualTo("False"), "also when it is on in its configuration file");
                Assert.That(LocalAgent.CreateStartInfo(@"C:\LiveView", 4445, ConnectionString, "password", String.Empty, false, true).Environment["ImageCaptureServer.Compress"], Is.EqualTo("True"));
                Assert.That(LocalAgent.CreateStartInfo(@"C:\LiveView", 4445, ConnectionString, "password", String.Empty, false, false).Environment.ContainsKey("ScreenCameras.Password"), Is.False, "the one in its configuration file is used");
                Assert.That(LocalAgent.IsStartedByLiveView, Is.False, "only for the agent, not for the other programs LiveView starts");
            }
        }

        [Test]
        public void TheProgramsStartedByTheAgentDoNotGetTheConnectionString()
        {
            Environment.SetEnvironmentVariable(LocalAgent.ConnectionStringVariable, ConnectionString);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(LocalAgent.TakeConnectionString(), Is.EqualTo(ConnectionString));
                Assert.That(LocalAgent.TakeConnectionString(), Is.Null);
            }
        }

        private static ProcessStartInfo CreateStartInfo(string exe, string arguments)
        {
            return new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true
            };
        }
    }
}
