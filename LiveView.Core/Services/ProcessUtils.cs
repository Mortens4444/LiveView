using LiveView.Core.Enums.Window;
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

        public static void ChangeExternalProcessesVisibility(List<Process> processes, CmdShow cmdShow)
        {
            var actualProcesses = processes.ToList();
            var handles = WinAPI.FindMainWindows(actualProcesses);
            foreach (var process in actualProcesses)
            {
                Task.Run(() =>
                {
                    if (!process.HasExited && handles.TryGetValue(process, out var handle))
                    {
                        WinAPI.ShowWindow(handle, cmdShow);
                    }
                });
            }
        }

        public static void Kill(IEnumerable<Process> processes)
        {
            var actualProcesses = processes.ToList();
            foreach (var process in actualProcesses)
            {
                Kill(process);
            }
        }

        public static void Kill(Process process)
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
                process.CloseMainWindow();
                process.WaitForExit(300);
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
