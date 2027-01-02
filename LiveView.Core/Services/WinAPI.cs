using LiveView.Core.Dto;
using LiveView.Core.Enums.Display;
using LiveView.Core.Enums.Keyboard;
using LiveView.Core.Enums.Window;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int width, int height, uint flags);

        /// <summary>Puts a topmost window above the other topmost ones; the focus stays where it is.</summary>
        public static bool BringToFrontWithoutActivation(IntPtr hWnd)
        {
            const uint noSize = 0x0001;
            const uint noMove = 0x0002;
            const uint noActivate = 0x0010;
            var topMost = new IntPtr(-1);
            return SetWindowPos(hWnd, topMost, 0, 0, 0, 0, noSize | noMove | noActivate);
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        /// <summary>The given top level windows from the lowest one to the topmost one. A window that does not exist (any more) is left out.</summary>
        public static List<IntPtr> SortBottomToTop(ICollection<IntPtr> windows)
        {
            var sorted = new List<IntPtr>();

            // The windows are enumerated from the topmost one.
            EnumWindows((hWnd, lParam) =>
            {
                if (windows.Contains(hWnd))
                {
                    sorted.Add(hWnd);
                }
                return true;
            }, IntPtr.Zero);
            sorted.Reverse();
            return sorted;
        }

        /// <summary>
        /// The visible main windows of a process, the topmost one first; empty when it has none (yet). Process.MainWindowHandle does not find the camera
        /// windows: they are not on the taskbar, so Windows Forms gives them a hidden owner window, and a window with an owner is not a main window there.
        /// The hidden windows are left out: every process with a window has several of them (e.g. that owner and the ones of the input method).
        /// A process without a window of its own (CameraApp showing its camera with a 32-bit copy, see X86CameraHost) gets the windows of its child processes.
        /// </summary>
        public static List<IntPtr> FindMainWindows(Process process)
        {
            if (process == null)
            {
                throw new ArgumentNullException(nameof(process));
            }

            var processId = (uint)process.Id;
            var own = new List<IntPtr>();
            var ofChildren = new List<IntPtr>();
            Dictionary<uint, uint> parents = null;

            EnumWindows((hWnd, lParam) =>
            {
                // The owner of a dialog or of a tooltip is visible: those are not main windows.
                if (!IsWindowVisible(hWnd) || IsWindowVisible(GetWindow(hWnd, OwnerOfWindow)))
                {
                    return true;
                }

                GetWindowThreadProcessId(hWnd, out uint windowProcessId);
                if (windowProcessId == processId)
                {
                    own.Add(hWnd);
                    return true;
                }

                parents = parents ?? GetParentProcessIds();
                if (parents.TryGetValue(windowProcessId, out var parentProcessId) && parentProcessId == processId)
                {
                    ofChildren.Add(hWnd);
                }
                return true;
            }, IntPtr.Zero);

            return own.Count > 0 ? own : ofChildren;
        }

        /// <summary>Asks the main windows of a process to close, without waiting for them. Returns false when it has no such window (yet).</summary>
        public static bool CloseMainWindows(Process process)
        {
            const uint wmClose = 0x0010;
            var windows = FindMainWindows(process);
            foreach (var window in windows)
            {
                PostMessage(window, wmClose, IntPtr.Zero, IntPtr.Zero);
            }
            return windows.Count > 0;
        }

        private const uint OwnerOfWindow = 4;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint command);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

        /// <summary>
        /// The connected input devices other than mice and keyboards (e.g. joysticks), as one text that changes when one of them is plugged in or removed.
        /// It is cheap, it can be asked again and again. Null when Windows does not tell them.
        /// </summary>
        public static string GetInputDevices()
        {
            const uint error = UInt32.MaxValue;
            const uint hid = 2;
            var size = (uint)Marshal.SizeOf<RawInputDevice>();
            uint count = 0;
            if (GetRawInputDeviceList(null, ref count, size) == error)
            {
                return null;
            }

            var devices = new RawInputDevice[count];
            var written = count == 0 ? 0 : GetRawInputDeviceList(devices, ref count, size);
            return written == error
                ? null
                : String.Join(" ", devices.Take((int)written).Where(device => device.Type == hid).Select(device => device.Handle.ToInt64()).OrderBy(handle => handle));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RawInputDevice
        {
            public IntPtr Handle;
            public uint Type;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputDeviceList([Out] RawInputDevice[] devices, ref uint count, uint size);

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
