using Database.Models;
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Services.VideoServer
{
    public static class VideoCameraMotionTrigger
    {
        private const int CheckIntervalMs = 100;
        private const int ReconnectIntervalMs = 10000;

        /// <summary>
        /// Watches the motion of the camera, and calls <paramref name="motionAction"/> when it lasts long enough. It connects again when the video server was restarted
        /// or was not available. Has to be called on the thread of the popup window: its ActiveX control belongs to that thread, the watching stays on it too.
        /// </summary>
        /// <returns>Whether the video server was connected within <paramref name="connectionTimeoutMs"/>; the watching goes on when it was not.</returns>
        public static async Task<bool> ConnectAsync(IMotionSignal signal, Camera camera, Action motionAction, Action<Exception> errorHandler, int connectionTimeoutMs,
            int reconnectIntervalMs = ReconnectIntervalMs, CancellationToken cancellationToken = default)
        {
            var stopwatch = new Stopwatch();
            var firstAnswer = new TaskCompletionSource<bool>();
            var connected = false;
            var watching = false;
            var reconnecting = false;

            async Task WatchMotionAsync()
            {
                if (watching)
                {
                    return;
                }

                watching = true;
                while (connected && !cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        ProcessMotionSignal(signal.Motion, stopwatch, camera, motionAction);
                    }
                    catch (Exception ex)
                    {
                        errorHandler(ex);
                    }
                    await Task.Delay(CheckIntervalMs);
                }

                watching = false;
                stopwatch.Reset(); // The motion before a lost connection does not count.
            }

            async Task ReconnectAsync()
            {
                if (reconnecting)
                {
                    return;
                }

                reconnecting = true;
                await Task.Delay(reconnectIntervalMs);
                reconnecting = false; // Before the connecting: it may fail at once, and that has to start the next attempt.
                if (connected || cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                try
                {
                    signal.Connect();
                }
                catch (Exception ex)
                {
                    errorHandler(ex);
                    _ = ReconnectAsync();
                }
            }

            signal.Connected += (sender, e) =>
            {
                connected = true;
                _ = firstAnswer.TrySetResult(true);
                _ = WatchMotionAsync();
            };
            signal.Disconnected += (sender, e) =>
            {
                connected = false;
                _ = firstAnswer.TrySetResult(false);
                _ = ReconnectAsync();
            };

            signal.Connect();

            var completedTask = await Task.WhenAny(firstAnswer.Task, Task.Delay(connectionTimeoutMs, cancellationToken));
            return completedTask == firstAnswer.Task && firstAnswer.Task.Result;
        }

        private static void ProcessMotionSignal(int motion, Stopwatch stopwatch, Camera camera, Action motionAction)
        {
            if (motion > camera.MotionTrigger)
            {
                if (!stopwatch.IsRunning)
                {
                    stopwatch.Restart();
                }
                else if (stopwatch.ElapsedMilliseconds > (camera.MotionTriggerMinimumLength ?? 0) * 1000)
                {
                    stopwatch.Reset();
                    motionAction();
                }
            }
            else
            {
                stopwatch.Reset();
            }
        }
    }
}
