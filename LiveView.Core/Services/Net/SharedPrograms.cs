using Mtf.Network.Interfaces;
using Mtf.Network.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// The programs whose windows may be watched as cameras (setting ScreenCameras.Programs). The camera of a program is program/notepad, or program/1234 with
    /// the process id, which is needed when the same program runs more than once.
    /// </summary>
    internal sealed class SharedPrograms
    {
        /// <summary>The names of the cameras of the programs start with it.</summary>
        public const string Prefix = "program/";

        private const string EveryProgram = "*";

        private readonly List<string> programs;

        /// <param name="setting">The names of the programs with or without .exe, separated by semicolons; *: every program.</param>
        public SharedPrograms(string setting)
        {
            programs = (setting ?? String.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(ProgramWindows.RemoveExtension)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>For the log: the cameras that can be watched.</summary>
        public IEnumerable<string> CameraNames => programs.Select(program => Prefix + (program == EveryProgram ? "<name or process id of a program>" : Uri.EscapeDataString(program)));

        /// <summary>Null when there is no such camera: the program is not in the setting, or no process has this id.</summary>
        public IImageSource GetSource(string cameraName, int maxWidth)
        {
            if (cameraName == null || !cameraName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var program = cameraName.Substring(Prefix.Length);
            if (TryGetProcessId(program, out var processId))
            {
                try
                {
                    return IsShared(ProgramWindows.GetProgramName(processId)) ? new ProgramWindowImageSource(processId) { MaxWidth = maxWidth } : null;
                }
                catch (ArgumentException)
                {
                    // It has just ended.
                    return null;
                }
            }

            // It does not have to run yet.
            program = ProgramWindows.RemoveExtension(program);
            return IsShared(program) ? new ProgramWindowImageSource(program) { MaxWidth = maxWidth } : null;
        }

        public static bool TryGetProcessId(string program, out int processId)
        {
            return Int32.TryParse(program, NumberStyles.None, CultureInfo.InvariantCulture, out processId);
        }

        private bool IsShared(string programName)
        {
            return !String.IsNullOrWhiteSpace(programName) && (programs.Contains(EveryProgram) || programs.Contains(programName, StringComparer.OrdinalIgnoreCase));
        }
    }
}
