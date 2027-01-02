using LiveView.Core.Enums.Window;
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services
{
    /// <summary>
    /// Shows and hides the window of another process (a camera of a grid, shown by CameraApp). The process creates its window only a little later: it is waited
    /// for, otherwise a window hidden too early would appear above the next grid. The handle is kept, because a hidden window cannot be found any more.
    /// </summary>
    public sealed class ProcessWindow
    {
        private const int SearchIntervalInMs = 100;
        private static readonly TimeSpan WindowTimeout = TimeSpan.FromSeconds(30);

        private readonly object sync = new object();
        private readonly Func<IntPtr> findWindow;
        private readonly Func<bool> hasExited;
        private readonly Action<IntPtr, bool> show;

        private IntPtr window;

        /// <summary>The last request. The requests are executed in the background, and their order is not certain.</summary>
        private volatile bool visible = true;

        public ProcessWindow(Process process)
            : this(() => WinAPI.FindMainWindows(process).FirstOrDefault(), () => process.HasExited, (handle, visible) => WinAPI.ShowWindow(handle, visible ? CmdShow.ShowNoActivate : CmdShow.Hide))
        {
            Process = process ?? throw new ArgumentNullException(nameof(process));
        }

        /// <summary>For the tests.</summary>
        public ProcessWindow(Func<IntPtr> findWindow, Func<bool> hasExited, Action<IntPtr, bool> show)
        {
            this.findWindow = findWindow ?? throw new ArgumentNullException(nameof(findWindow));
            this.hasExited = hasExited ?? throw new ArgumentNullException(nameof(hasExited));
            this.show = show ?? throw new ArgumentNullException(nameof(show));
        }

        public Process Process { get; }

        /// <summary>It does not wait for the window.</summary>
        public Task SetVisibleAsync(bool visible)
        {
            this.visible = visible;
            return Task.Run(Apply);
        }

        private void Apply()
        {
            try
            {
                lock (sync)
                {
                    var waited = Stopwatch.StartNew();
                    while (window == IntPtr.Zero && !hasExited() && waited.Elapsed < WindowTimeout)
                    {
                        window = findWindow();
                        if (window == IntPtr.Zero)
                        {
                            Thread.Sleep(SearchIntervalInMs);
                        }
                    }

                    if (window != IntPtr.Zero)
                    {
                        show(window, visible);
                    }
                }
            }
            catch (InvalidOperationException)
            {
                // The process has stopped.
            }
        }
    }
}
