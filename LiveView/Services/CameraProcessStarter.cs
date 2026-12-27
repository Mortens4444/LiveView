using LiveView.Core.Services;
using LiveView.Presenters;
using LiveView.Services.Template;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace LiveView.Services
{
    /// <summary>
    /// Starts the camera application on this machine and watches it: logs why it stopped, and starts it again when it crashed while a camera
    /// was shown (<see cref="MaxRestarts"/> times in <see cref="RestartInterval"/> for a camera at most).
    /// </summary>
    public class CameraProcessStarter
    {
        /// <summary>The arguments of the camera application: agent id (0: this machine), user id, camera...</summary>
        private const int UserIdArgumentIndex = 1;

        public const int MaxRestarts = 3;
        public static readonly TimeSpan RestartInterval = TimeSpan.FromMinutes(10);

        // Common for every instance: the Control Center can be closed and opened again.
        private static readonly RestartLimiter CommonRestartLimiter = new RestartLimiter(MaxRestarts, RestartInterval);
        private static readonly ConcurrentDictionary<int, byte> WatchedProcessIds = new ConcurrentDictionary<int, byte>();

        private readonly Func<long?> getLoggedInUserId;
        private readonly Action<string> showError;
        private readonly ILogger logger;
        private readonly Func<string, Process> startProcess;
        private readonly RestartLimiter restartLimiter;
        private readonly TimeSpan restartDelay;

        public CameraProcessStarter(Func<long?> getLoggedInUserId, Action<string> showError, ILogger logger)
            : this(getLoggedInUserId, showError, logger, arguments => AppStarter.Start(Database.Constants.CameraAppExe, arguments, logger), CommonRestartLimiter, TimeSpan.FromSeconds(2))
        {
        }

        /// <summary>For the tests.</summary>
        public CameraProcessStarter(Func<long?> getLoggedInUserId, Action<string> showError, ILogger logger, Func<string, Process> startProcess, RestartLimiter restartLimiter, TimeSpan restartDelay)
        {
            this.getLoggedInUserId = getLoggedInUserId;
            this.showError = showError;
            this.logger = logger;
            this.startProcess = startProcess;
            this.restartLimiter = restartLimiter;
            this.restartDelay = restartDelay;
        }

        /// <summary>True until the exit of a process started here has been handled.</summary>
        public static bool IsWatched(int processId)
        {
            return WatchedProcessIds.ContainsKey(processId);
        }

        /// <returns>The process; null when it could not be started (the error has been shown).</returns>
        public Process Start(string arguments)
        {
            logger.LogInformation($"Starting {Database.Constants.CameraAppExe} with arguments: {arguments}");
            var process = startProcess(arguments);
            if (process != null)
            {
                Watch(process, arguments);
            }
            return process;
        }

        /// <summary>
        /// CameraApp shows its own errors, but they are not in this log: they are reported back (see <see cref="ChildProcessErrorReport"/>)
        /// and logged here when the process stops with an error. A crash without a report is shown here, because nobody showed it.
        /// </summary>
        private void Watch(Process process, string arguments)
        {
            int processId;
            try
            {
                processId = process.Id;
                WatchedProcessIds[processId] = 0;
                process.Exited += (sender, e) => _ = HandleExitAsync(process, processId, arguments);
                process.EnableRaisingEvents = true;
            }
            catch (InvalidOperationException ex)
            {
                logger.LogError(ex, $"{Database.Constants.CameraAppExe} cannot be watched (arguments: {arguments}).");
                return;
            }

            logger.LogInformation($"{Database.Constants.CameraAppExe} started (process id: {processId}).");
        }

        private async Task HandleExitAsync(Process process, int processId, string arguments)
        {
            try
            {
                var exitCode = process.ExitCode;
                var cameraProcess = ControlCenterPresenter.CameraProcess;

                // A window that crashed or was killed could not unregister itself: its close button must disappear from the Control Center.
                var registeredCameras = Globals.CameraProcessInfo.Where(cameraProcessInfo => cameraProcessInfo.Value.ProcessId == processId).ToList();
                foreach (var registeredCamera in registeredCameras)
                {
                    Globals.CameraProcessInfo.TryRemove(registeredCamera.Key, out _);
                }

                var report = ChildProcessErrorReport.TryRead(processId);
                if (report == null && !IsCrash(exitCode))
                {
                    logger.LogInformation($"{Database.Constants.CameraAppExe} (process id: {processId}) exited with code {exitCode}.");
                    return;
                }

                logger.LogError($"{Database.Constants.CameraAppExe} (process id: {processId}, arguments: {arguments}) stopped with exit code {exitCode}.{Environment.NewLine}" +
                    (report ?? "It stopped before it could report the reason."));

                // A camera that could not even open its window (it has not been registered) would fail again.
                if (IsCrash(exitCode) && registeredCameras.Count > 0 && await RestartAsync(process, cameraProcess, arguments).ConfigureAwait(false))
                {
                    return;
                }

                if (report == null)
                {
                    showError($"The camera window stopped unexpectedly (exit code: {exitCode}). See the log for details.");
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"The exit of {Database.Constants.CameraAppExe} (process id: {processId}) cannot be handled.");
            }
            finally
            {
                WatchedProcessIds.TryRemove(processId, out _);
            }
        }

        private static bool IsCrash(int exitCode)
        {
            return exitCode != 0 && exitCode != ChildProcessErrorReport.KilledExitCode;
        }

        /// <returns>False when the user has to know that the camera stopped.</returns>
        private async Task<bool> RestartAsync(Process crashedProcess, Process cameraProcess, string arguments)
        {
            await Task.Delay(restartDelay).ConfigureAwait(false);
            if (!ReferenceEquals(cameraProcess, ControlCenterPresenter.CameraProcess))
            {
                logger.LogInformation($"{Database.Constants.CameraAppExe} is not restarted, another camera has been opened or it has been closed.");
                return true;
            }

            var userId = getLoggedInUserId();
            if (userId == null)
            {
                logger.LogInformation($"{Database.Constants.CameraAppExe} is not restarted, nobody is logged in.");
                return true;
            }

            var camera = TemplateStarter.ReplaceProcessParameter(arguments, UserIdArgumentIndex, String.Empty);
            if (!restartLimiter.TryRestart(camera, DateTime.UtcNow))
            {
                logger.LogError($"{Database.Constants.CameraAppExe} is not restarted again, it stopped too many times (arguments: {arguments}).");
                return false;
            }

            logger.LogWarning($"{Database.Constants.CameraAppExe} is restarted (arguments: {arguments}).");
            var process = Start(TemplateStarter.ReplaceProcessParameter(arguments, UserIdArgumentIndex, userId.Value.ToString(CultureInfo.InvariantCulture)));
            if (ReferenceEquals(crashedProcess, cameraProcess))
            {
                ControlCenterPresenter.CameraProcess = process;
            }
            return true;
        }
    }
}
