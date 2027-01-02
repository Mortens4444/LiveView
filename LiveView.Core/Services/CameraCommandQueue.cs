using System;
using System.Threading.Tasks;

namespace LiveView.Core.Services
{
    /// <summary>
    /// Sends the PTZ commands of a full screen camera (move, stop, preset) in the background, one after the other, with <see cref="UriCaller.SendCommand"/> (GET).
    /// A camera on a slow network answers in seconds: a command that comes while one is being sent replaces the waiting one, so only the latest is sent next
    /// (e.g. the stop after a move) and the camera does not lag behind the joystick. The caller (the network thread of the camera window) is never blocked.
    /// </summary>
    public sealed class CameraCommandQueue
    {
        public static CameraCommandQueue Default { get; } = new CameraCommandQueue(url => UriCaller.SendCommand(url));

        private readonly Func<string, string> send;
        private readonly object sync = new object();
        private string waiting;
        private bool sending;

        /// <param name="send">Sends a URL; returns null when the camera accepted it, otherwise the reason.</param>
        public CameraCommandQueue(Func<string, string> send)
        {
            this.send = send ?? throw new ArgumentNullException(nameof(send));
        }

        /// <summary>A command did not reach the camera or was refused, with the reason (without the URL). It comes on the thread of the sending, a subscriber must not block it.</summary>
        public event Action<string> Failed;

        /// <summary>The task of the current sending (for tests); completed when nothing is being sent.</summary>
        public Task Current { get; private set; } = Task.CompletedTask;

        public void Send(string url)
        {
            if (String.IsNullOrWhiteSpace(url))
            {
                return;
            }

            lock (sync)
            {
                waiting = url;
                if (sending)
                {
                    return;
                }
                sending = true;
                Current = Task.Run(SendWaiting);
            }
        }

        private void SendWaiting()
        {
            while (true)
            {
                string url;
                lock (sync)
                {
                    url = waiting;
                    waiting = null;
                    if (url == null)
                    {
                        sending = false;
                        return;
                    }
                }

                string error;
                try
                {
                    error = send(url);
                }
                catch (Exception ex)
                {
                    error = ex.GetBaseException().Message;
                }

                if (error != null)
                {
                    Console.Error.WriteLine($"PTZ command not accepted by the camera: {error}");
                    Failed?.Invoke(error);
                }
            }
        }
    }
}
