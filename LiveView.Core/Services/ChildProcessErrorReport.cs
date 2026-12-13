using System;
using System.Diagnostics;
using System.IO;

namespace LiveView.Core.Services
{
    /// <summary>
    /// Lets an application started by LiveView (CameraApp...) tell LiveView why it stopped with an error.
    /// The child writes the error into a file named after its process id and LiveView reads it when the process exited.
    /// A file is used, because the child's own log is not visible to LiveView: in in-memory mode every process has its own storage,
    /// and when the database is the problem, the child cannot log into it either.
    /// </summary>
    public static class ChildProcessErrorReport
    {
        /// <summary>The exit code of a child that could not start (or stopped) because of an error.</summary>
        public const int ErrorExitCode = 1;

        /// <summary>The exit code of a process that was killed (Process.Kill), it is not an error of the child.</summary>
        public const int KilledExitCode = -1;

        public static string GetPath(int processId)
        {
            return Path.Combine(Path.GetTempPath(), "Sziltech", "LiveView", $"ChildProcess-{processId}.error.txt");
        }

        /// <summary>Called by the child. Never throws: reporting must not hide the original error.</summary>
        public static void Write(Exception exception)
        {
            if (exception == null)
            {
                return;
            }

            try
            {
                using (var currentProcess = Process.GetCurrentProcess())
                {
                    var path = GetPath(currentProcess.Id);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, exception.ToString());
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Console.Error.WriteLine(ex);
            }
        }

        /// <summary>Called by LiveView after the child exited. Returns the reported error (and deletes the report), or null when there is none.</summary>
        public static string TryRead(int processId)
        {
            var path = GetPath(processId);
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                var report = File.ReadAllText(path);
                File.Delete(path);
                return report;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Console.Error.WriteLine(ex);
                return null;
            }
        }
    }
}
