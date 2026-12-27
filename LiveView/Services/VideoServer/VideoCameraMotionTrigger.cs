using AxVIDEOCONTROL4Lib;
using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Interfaces;
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Services.VideoServer
{
    public static class VideoCameraMotionTrigger
    {
        /// <summary>
        /// Watches the motion of the camera until the video server disconnects, and calls <paramref name="motionAction"/> when it lasts long enough.
        /// Has to be called on the thread of the popup window: its ActiveX control belongs to that thread, the watching stays on it too.
        /// </summary>
        public static async Task<bool> ConnectAsync(IMotionPopupView motionPopup, Camera camera, Database.Models.VideoServer server, Action motionAction, Action<Exception> errorHandler, int connectionTimeoutMs, CancellationToken cancellationToken = default)
        {
            var stopwatch = new Stopwatch();
            var connectTcs = new TaskCompletionSource<bool>();
            var disconnected = false;

            async Task WatchMotionAsync()
            {
                while (!disconnected && !cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        ProcessMotionSignal(motionPopup, stopwatch, camera, motionAction);
                    }
                    catch (Exception ex)
                    {
                        errorHandler(ex);
                    }
                    await Task.Delay(100);
                }
            }

            void OnConnect(object sender, EventArgs e)
            {
                connectTcs.TrySetResult(true);
                _ = WatchMotionAsync();
            }

            void OnConnectFailed(object sender, _DVideoMotionEvents_onConnectFailedEvent e)
            {
                connectTcs.TrySetResult(false);
            }

            void OnDisconnect(object sender, EventArgs e)
            {
                disconnected = true;
                motionPopup.AxVideoMotion.onConnect -= OnConnect;
                motionPopup.AxVideoMotion.onConnectFailed -= OnConnectFailed;
                motionPopup.AxVideoMotion.onDisconnect -= OnDisconnect;
            }

            motionPopup.AxVideoMotion.onConnect += OnConnect;
            motionPopup.AxVideoMotion.onConnectFailed += OnConnectFailed;
            motionPopup.AxVideoMotion.onDisconnect += OnDisconnect;

            motionPopup.AxVideoMotion.Connect(server.IpAddress, camera.Guid, server.Username, VideoServerPasswordCryptor.PasswordDecrypt(server.EncryptedPassword));

            var completedTask = await Task.WhenAny(connectTcs.Task, Task.Delay(connectionTimeoutMs, cancellationToken));
            if (completedTask != connectTcs.Task)
            {
                return false;
            }

            return connectTcs.Task.Result;
        }

        private static void ProcessMotionSignal(IMotionPopupView motionPopup, Stopwatch stopwatch, Camera camera, Action motionAction)
        {
            if (motionPopup.AxVideoMotion.Motion > (short)camera.MotionTrigger)
            {
                if (!stopwatch.IsRunning)
                {
                    stopwatch.Restart();
                }
                else if (stopwatch.ElapsedMilliseconds > camera.MotionTriggerMinimumLength * 1000)
                {
                    motionAction();
                    stopwatch.Reset();
                }
            }
            else
            {
                if (stopwatch.IsRunning)
                {
                    stopwatch.Stop();
                    stopwatch.Reset();
                }
            }
        }
    }
}
