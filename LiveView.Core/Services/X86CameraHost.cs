using Database.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace LiveView.Core.Services
{
    /// <summary>
    /// CameraApp and Sequence run as 64-bit processes, but two kinds of cameras need 32-bit libraries: the ActiveX video control (VideoControl4.ocx)
    /// and the Sunell SDK. Their windows are shown by small 32-bit copies of CameraApp: Camera.VideoControl.exe and Camera.Sunell.exe.
    /// <list type="bullet">
    /// <item>A 32-bit process (e.g. the copy itself) shows every camera itself, as before.</item>
    /// <item>The copy runs in a job of the starting process: it stops with it (also when the starting process is killed).</item>
    /// <item>The copy reports the process id of the starting process (<see cref="ProcessIdVariable"/>, see <see cref="ProcessUtils.GetProcessId"/>):
    /// LiveView and the agent know that process, and stopping it stops the copy too.</item>
    /// </list>
    /// </summary>
    public static class X86CameraHost
    {
        public const string VideoControlExe = "Camera.VideoControl.exe";
        public const string SunellExe = "Camera.Sunell.exe";

        /// <summary>Set for the 32-bit copy: the process id it reports instead of its own one.</summary>
        public const string ProcessIdVariable = "LIVEVIEW_CAMERA_PROCESS_ID";

        private static readonly object Sync = new object();
        private static IntPtr job;

        /// <summary>The 32-bit program that shows a camera of <paramref name="mode"/>, or null when any process can show it.</summary>
        public static string GetHostExe(CameraMode mode)
        {
            switch (mode)
            {
                case CameraMode.AxVideoPlayer:
                    return VideoControlExe;
                case CameraMode.SunellCamera:
                case CameraMode.SunellLegacyCamera:
                    return SunellExe;
                default:
                    return null;
            }
        }

        /// <summary>True when this process cannot show a camera of <paramref name="mode"/> itself (it is 64-bit and the camera needs a 32-bit library).</summary>
        public static bool IsNeeded(CameraMode mode)
        {
            return Environment.Is64BitProcess && GetHostExe(mode) != null;
        }

        /// <summary>True in a 32-bit copy started by <see cref="Start"/>.</summary>
        public static bool IsHosted => !String.IsNullOrEmpty(Environment.GetEnvironmentVariable(ProcessIdVariable));

        /// <summary>
        /// Starts the 32-bit copy for a camera of <paramref name="mode"/> with the CameraApp <paramref name="arguments"/>.
        /// It reports <paramref name="reportedProcessId"/> as its process id and stops with this process.
        /// </summary>
        public static Process Start(CameraMode mode, IEnumerable<string> arguments, int reportedProcessId)
        {
            var exe = GetHostExe(mode) ?? throw new ArgumentException($"A camera of mode {mode} needs no 32-bit program.", nameof(mode));
            var path = Path.Combine(AppContext.BaseDirectory, exe);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"{exe} shows the cameras of mode {mode} (they need 32-bit libraries), but it is not next to {Path.GetFileName(Environment.ProcessPath)}.", path);
            }

            var startInfo = new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                WorkingDirectory = AppContext.BaseDirectory
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            startInfo.Environment[ProcessIdVariable] = reportedProcessId.ToString(CultureInfo.InvariantCulture);
            var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"{exe} could not be started.");
            AddToJob(process);
            return process;
        }

        /// <summary>CameraApp: shows the camera with the 32-bit copy and waits for it. Returns its exit code (the exit code of CameraApp).</summary>
        public static int Run(CameraMode mode, string[] arguments)
        {
            using (var process = Start(mode, arguments ?? Array.Empty<string>(), ProcessUtils.GetProcessId()))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        /// <summary>One job per process, closed (and so its processes killed) when the process ends, however it ends.</summary>
        internal static void AddToJob(Process process)
        {
            lock (Sync)
            {
                if (job == IntPtr.Zero)
                {
                    job = NativeMethods.CreateJobObject(IntPtr.Zero, null);
                    if (job == IntPtr.Zero)
                    {
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    }

                    var information = new NativeMethods.JobObjectExtendedLimitInformation
                    {
                        BasicLimitInformation = new NativeMethods.JobObjectBasicLimitInformation { LimitFlags = NativeMethods.JobObjectLimitKillOnJobClose }
                    };
                    var length = Marshal.SizeOf<NativeMethods.JobObjectExtendedLimitInformation>();
                    var pointer = Marshal.AllocHGlobal(length);
                    try
                    {
                        Marshal.StructureToPtr(information, pointer, false);
                        if (!NativeMethods.SetInformationJobObject(job, NativeMethods.JobObjectExtendedLimitInformationClass, pointer, (uint)length))
                        {
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(pointer);
                    }
                }

                if (!NativeMethods.AssignProcessToJobObject(job, process.Handle))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }
            }
        }

        private static class NativeMethods
        {
            public const int JobObjectExtendedLimitInformationClass = 9;
            public const uint JobObjectLimitKillOnJobClose = 0x2000;

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern IntPtr CreateJobObject(IntPtr jobAttributes, string name);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetInformationJobObject(IntPtr job, int infoClass, IntPtr info, uint length);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

            [StructLayout(LayoutKind.Sequential)]
            public struct JobObjectBasicLimitInformation
            {
                public long PerProcessUserTimeLimit;
                public long PerJobUserTimeLimit;
                public uint LimitFlags;
                public UIntPtr MinimumWorkingSetSize;
                public UIntPtr MaximumWorkingSetSize;
                public uint ActiveProcessLimit;
                public UIntPtr Affinity;
                public uint PriorityClass;
                public uint SchedulingClass;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct IoCounters
            {
                public ulong ReadOperationCount;
                public ulong WriteOperationCount;
                public ulong OtherOperationCount;
                public ulong ReadTransferCount;
                public ulong WriteTransferCount;
                public ulong OtherTransferCount;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct JobObjectExtendedLimitInformation
            {
                public JobObjectBasicLimitInformation BasicLimitInformation;
                public IoCounters IoInfo;
                public UIntPtr ProcessMemoryLimit;
                public UIntPtr JobMemoryLimit;
                public UIntPtr PeakProcessMemoryUsed;
                public UIntPtr PeakJobMemoryUsed;
            }
        }
    }
}
