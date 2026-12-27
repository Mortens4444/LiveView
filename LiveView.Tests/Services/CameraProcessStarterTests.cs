using LiveView.Dto;
using LiveView.Presenters;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Net.Sockets;

namespace LiveView.Tests.Services
{
    /// <summary>The camera application is replaced with a command that waits for its input, then stops with the given exit code. No window is opened.</summary>
    [TestFixture]
    [NonParallelizable]
    public class CameraProcessStarterTests
    {
        private const int CrashExitCode = 5;
        private static readonly TimeSpan RestartDelay = TimeSpan.FromMilliseconds(500);
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly ConcurrentQueue<string> startedArguments = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> errors = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<Process> processes = new ConcurrentQueue<Process>();
        private long? loggedInUserId;
        private CameraProcessStarter starter;

        [SetUp]
        public void SetUp()
        {
            startedArguments.Clear();
            errors.Clear();
            Globals.CameraProcessInfo.Clear();
            loggedInUserId = 7;
            starter = new CameraProcessStarter(() => loggedInUserId, errors.Enqueue, Substitute.For<ILogger>(), StartProcess, new RestartLimiter(2, TimeSpan.FromMinutes(1)), RestartDelay);
        }

        [TearDown]
        public void TearDown()
        {
            ControlCenterPresenter.CameraProcess = null;
            Globals.CameraProcessInfo.Clear();
            while (processes.TryDequeue(out var process))
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
                process.Dispose();
            }
        }

        [Test]
        public void CrashedCameraIsRestartedForTheLoggedInUserUntilTheLimit()
        {
            OpenCamera("0 3 12 1");

            Exit(CrashExitCode);
            WaitForStart(2);
            Exit(CrashExitCode);
            WaitForStart(3);
            Exit(CrashExitCode);

            Assert.That(() => errors.Count, Is.EqualTo(1).After((int)Timeout.TotalMilliseconds, 20), "The error is shown when the camera is given up.");
            Assert.That(startedArguments, Is.EqualTo(new[] { "0 3 12 1", "0 7 12 1", "0 7 12 1" }));
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void ClosedOrKilledCameraIsNotRestarted(int exitCode)
        {
            OpenCamera("0 7 12 1");

            Exit(exitCode);

            AssertNotRestarted(expectedErrors: 0);
            Assert.That(Globals.CameraProcessInfo, Is.Empty);
        }

        [Test]
        public void CameraThatCouldNotOpenItsWindowIsNotRestarted()
        {
            ControlCenterPresenter.CameraProcess = starter.Start("0 7 12 1");

            Exit(CrashExitCode);

            AssertNotRestarted(expectedErrors: 1);
        }

        [Test]
        public void CrashedCameraIsNotRestartedWhenItHasBeenClosedMeanwhile()
        {
            OpenCamera("0 7 12 1");

            Exit(CrashExitCode);
            Assert.That(() => Globals.CameraProcessInfo, Is.Empty.After((int)Timeout.TotalMilliseconds, 5), "The crash is noticed, the restart is waiting.");
            ControlCenterPresenter.CameraProcess = null;

            AssertNotRestarted(expectedErrors: 0);
        }

        [Test]
        public void CrashedCameraIsNotRestartedAfterLogout()
        {
            OpenCamera("0 7 12 1");
            loggedInUserId = null;

            Exit(CrashExitCode);

            AssertNotRestarted(expectedErrors: 0);
        }

        private void OpenCamera(string arguments)
        {
            ControlCenterPresenter.CameraProcess = starter.Start(arguments);
            Register(ControlCenterPresenter.CameraProcess);
        }

        /// <summary>The camera window registers itself on the server of LiveView.</summary>
        private static void Register(Process process)
        {
            Globals.CameraProcessInfo.TryAdd(new Socket(SocketType.Stream, ProtocolType.Tcp), new CameraProcessInfo { ProcessId = process.Id });
        }

        private void Exit(int exitCode)
        {
            processes.Last().StandardInput.WriteLine(exitCode);
        }

        private void WaitForStart(int count)
        {
            Assert.That(() => startedArguments.Count, Is.EqualTo(count).After((int)Timeout.TotalMilliseconds, 20));
            Assert.That(() => ReferenceEquals(ControlCenterPresenter.CameraProcess, processes.Last()), Is.True.After((int)Timeout.TotalMilliseconds, 20));
            Register(processes.Last());
        }

        private void AssertNotRestarted(int expectedErrors)
        {
            var processId = processes.Last().Id;
            Assert.That(() => CameraProcessStarter.IsWatched(processId), Is.False.After((int)Timeout.TotalMilliseconds, 20));
            Assert.That(startedArguments, Has.Count.EqualTo(1));
            Assert.That(errors, Has.Count.EqualTo(expectedErrors));
        }

        private Process StartProcess(string arguments)
        {
            var process = Process.Start(new ProcessStartInfo("cmd.exe", "/v:on /c \"set /p code= & exit !code!\"")
            {
                CreateNoWindow = true,
                RedirectStandardInput = true,
                UseShellExecute = false
            });
            processes.Enqueue(process);
            startedArguments.Enqueue(arguments);
            return process;
        }
    }
}
