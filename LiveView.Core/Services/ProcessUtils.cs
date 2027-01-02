using Mtf.MessageBoxes;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace LiveView.Core.Services
{
    public static class ProcessUtils
    {
        private const int CloseCheckIntervalInMs = 50;
        private const int DefaultCloseTimeoutInMs = 300;

        /// <summary>More than the time a camera window waits for its last PTZ command.</summary>
        public const int CameraCloseTimeoutInMs = 5000;

        /// <summary>
        /// The id of this process as LiveView knows it: the own id, or, in the 32-bit copy of CameraApp, the id of the process that started it
        /// (LiveView and the agent stop that one, and the copy stops with it), see <see cref="X86CameraHost"/>.
        /// </summary>
        public static int GetProcessId()
        {
            var reported = Environment.GetEnvironmentVariable(X86CameraHost.ProcessIdVariable);
            return Int32.TryParse(reported, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var processId) && processId > 0
                ? processId
                : Environment.ProcessId;
        }

        /// <summary>
        /// Closes a camera window without waiting for it. The camera gets time to stop: when it is moving, its window sends the stop command at the closing,
        /// and a process that is killed too early leaves the camera turning. It is killed only when it does not stop in <see cref="CameraCloseTimeoutInMs"/>.
        /// </summary>
        public static Task CloseCameraAsync(Process process)
        {
            return process == null ? Task.CompletedTask : Task.Run(() => Kill(process, CameraCloseTimeoutInMs));
        }

        public static void Kill(IEnumerable<Process> processes)
        {
            var actualProcesses = processes.ToList();
            foreach (var process in actualProcesses)
            {
                Kill(process);
            }
        }

        /// <param name="closeTimeoutInMs">The process is asked to close its window first, and it is killed when it is still running after this time.</param>
        public static void Kill(Process process, int closeTimeoutInMs = DefaultCloseTimeoutInMs)
        {
            if (process == null)
            {
                return;
            }
            try
            {
                if (process.HasExited)
                {
                    return;
                }
            }
            catch (InvalidOperationException ex)
            {
                // Process already exited or not available.
                DebugErrorBox.Show(ex);
                return;
            }

            try
            {
                // A process that has just been started gets its window only now, and a window that is being closed already is hidden: both are waited for.
                var waited = Stopwatch.StartNew();
                var asked = false;
                do
                {
                    asked = asked || WinAPI.CloseMainWindows(process);
                }
                while (!process.WaitForExit(CloseCheckIntervalInMs) && waited.ElapsedMilliseconds < closeTimeoutInMs);
            }
            catch (Exception ex)
            {
                // Ignore any error while closing window.
                DebugErrorBox.Show(ex);
            }

            try
            {
                if (!process.HasExited)
                {
#if NET5_0_OR_GREATER
                    process.Kill(true);
#else
                    process.Kill();
#endif
                }
            }
            catch (Exception ex)
            {
                // Ignore any error while killing process.
                DebugErrorBox.Show(ex);
            }
        }
    }
}
