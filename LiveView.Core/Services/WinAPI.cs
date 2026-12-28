using LiveView.Core.Dto;
using LiveView.Core.Enums.Display;
using LiveView.Core.Enums.Keyboard;
using LiveView.Core.Enums.Window;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LiveView.Core.Services
{
    public static class WinAPI
    {
        [DllImport("User32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, ModifierKeys fsModifiers, VirtualKeyCodes vk);

        /// <summary>The window is seen on the screen, but not on the pictures of the screen (Windows 10 2004 or newer; on an older one the call fails).</summary>
        public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

        /// <summary>Only for a top level window of this process.</summary>
        [DllImport("User32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

        [DllImport("User32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("User32.dll", CharSet = CharSet.Auto)]
        public static extern int SendMessage(uint hWnd, uint msg, IntPtr wParam, string lParam);

        [DllImport("User32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessageTimeout(uint hWnd, uint msg, IntPtr wParam, string lParam, uint flags, int timeout, out IntPtr result);

        [DllImport("User32.dll", CharSet = CharSet.Auto)]
        public static extern bool SetCursorPos(int x, int y);

        [DllImport("Kernel32.dll")]
        public static extern ulong GetTickCount64();

        [DllImport("User32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        public static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

        [DllImport("User32.dll")]
        public static extern bool EnumDisplaySettingsEx(string lpszDeviceName, EDSModeNum iModeNum, ref DEVMODE lpDevMode, EDSFlags dwFlags);

        [DllImport("User32.dll", SetLastError = true)]
        public static extern IntPtr MonitorFromPoint(POINT pt, MonitorOptions dwFlags);

        [DllImport("User32.dll")]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("User32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("User32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, CmdShow nCmdShow);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        /// <summary>
        /// The first window of every process. A process without a window of its own (CameraApp showing its camera with a 32-bit copy, see X86CameraHost)
        /// gets the window of its child process.
        /// </summary>
        public static Dictionary<Process, IntPtr> FindMainWindows(IEnumerable<Process> processes)
        {
            var processWindowHandles = new Dictionary<Process, IntPtr>();
            Dictionary<uint, uint> parents = null;

            EnumWindows((hWnd, lParam) =>
            {
                GetWindowThreadProcessId(hWnd, out uint windowProcessId);

                foreach (var process in processes)
                {
                    if (windowProcessId == process.Id && !processWindowHandles.ContainsKey(process))
                    {
                        processWindowHandles[process] = hWnd;
                        return true;
                    }
                }

                parents = parents ?? GetParentProcessIds();
                if (parents.TryGetValue(windowProcessId, out var parentProcessId))
                {
                    foreach (var process in processes)
                    {
                        if (parentProcessId == process.Id && !processWindowHandles.ContainsKey(process))
                        {
                            processWindowHandles[process] = hWnd;
                            break;
                        }
                    }
                }
                return true;
            }, IntPtr.Zero);

            return processWindowHandles;
        }

        /// <summary>The parent process id of every running process.</summary>
        private static Dictionary<uint, uint> GetParentProcessIds()
        {
            var result = new Dictionary<uint, uint>();
            var snapshot = CreateToolhelp32Snapshot(SnapshotProcess, 0);
            if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1))
            {
                return result;
            }

            try
            {
                var entry = new ProcessEntry32 { Size = (uint)Marshal.SizeOf<ProcessEntry32>() };
                if (Process32First(snapshot, ref entry))
                {
                    do
                    {
                        result[entry.ProcessId] = entry.ParentProcessId;
                    }
                    while (Process32Next(snapshot, ref entry));
                }
            }
            finally
            {
                CloseHandle(snapshot);
            }

            return result;
        }

        private const uint SnapshotProcess = 0x00000002;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "Process32FirstW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry32 entry);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "Process32NextW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry32 entry);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ProcessEntry32
        {
            public uint Size;
            public uint Usage;
            public uint ProcessId;
            public UIntPtr DefaultHeapId;
            public uint ModuleId;
            public uint Threads;
            public uint ParentProcessId;
            public int PriorityClassBase;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string ExeFile;
        }
    }
}
