using LiveView.Agent.Maui.Interfaces;
using Mtf.Network;
using Mtf.Network.EventArg;
using Mtf.Network.Interfaces;
using System.Net;

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// A camera of the phone as LiveView sees it: every camera has its own port. Phones usually open only one camera at a time, so while another
    /// one is open, the last picture of this one is sent again.
    /// </summary>
    public sealed class CameraFeed : ICompressibleImageSource, IDisposable
    {
        private const int PollMilliseconds = 100;

        /// <summary>
        /// LiveView connects again when it gets no picture for 15 seconds.
        /// </summary>
        private const int ResendMilliseconds = 2000;

        private const int LongerSide = 1280;

        /// <summary>
        /// During a call the movement has to be smooth: more pictures in a second, but smaller ones.
        /// </summary>
        private const int CallLongerSide = 960;
        private const int CallFps = 15;

        private readonly ImageCaptureServer server;
        private readonly int fps;
        private volatile IPhoneCameraDevice? device;
        private volatile bool isRunning;
        private volatile bool isInCall;
        private byte[]? lastPicture;
        private long lastSentAt;
        private string? lastError;

        /// <param name="name">The name LiveView shows for the camera.</param>
        /// <param name="compress">See <see cref="SetCompression"/>.</param>
        public CameraFeed(string name, PhoneCamera camera, int bufferSize, int fps, bool compress, string password)
        {
            Name = name;
            Camera = camera;
            this.fps = fps;

            // LiveView gets the picture only with the camera stream password of its General options.
            server = new ImageCaptureServer(this, name) { BufferSize = bufferSize, FPS = fps, Password = password };
            SetCompression(compress);
            server.ErrorOccurred += Server_ErrorOccurred;
        }

        /// <summary>
        /// Raised on a background thread.
        /// </summary>
        public event EventHandler<ExceptionEventArgs>? ErrorOccurred;

        public string Name { get; }

        public PhoneCamera Camera { get; }

        /// <summary>
        /// 0 until it is started.
        /// </summary>
        public int Port { get; private set; }

        public bool IsOpen => device != null;

        public bool IsRunning => isRunning;

        public bool IsWatched => isRunning && server.Server?.ConnectedClients.IsEmpty == false;

        /// <summary>
        /// The camera has to give WebP pictures. Set by the server, see <see cref="SetCompression"/>.
        /// </summary>
        public bool Compress { get; set; }

        /// <param name="compress">The pictures are sent as WebP instead of JPEG, where the phone can make it. It works while the camera is sent too.</param>
        public void SetCompression(bool compress)
        {
            server.Compress = compress && PictureEncoder.IsWebPSupported;
        }

        /// <param name="isInCall">There is a video call, in which this camera may be seen.</param>
        public void SetCall(bool isInCall)
        {
            this.isInCall = isInCall;
            server.FPS = isInCall ? Math.Max(fps, CallFps) : fps;
        }

        public void Start()
        {
            // No address: the server listens on every interface. LiveView connects to the address the agent reached it
            // from, and that is only known once connected. The capture server owns (and disposes) the token source.
            var listener = server.StartVideoCaptureServer(new CancellationTokenSource());
            listener.ErrorOccurred += Server_ErrorOccurred;
            Port = ((IPEndPoint)listener.Socket.LocalEndPoint!).Port;
            isRunning = true;
        }

        /// <param name="device">It gives the pictures of this camera from now on.</param>
        public void Open(IPhoneCameraDevice device)
        {
            this.device = device;
        }

        public void Close()
        {
            device = null;
        }

        public void Dispose()
        {
            isRunning = false;
            server.Dispose();
        }

        /// <summary>
        /// Waits until there is a picture to send. Nothing is captured while nobody watches it.
        /// </summary>
        public async Task<byte[]> CaptureAsync(CancellationToken token)
        {
            while (true)
            {
                if (!IsWatched)
                {
                    // It would be too old for the next one who watches it.
                    lastPicture = null;
                }
                else if (device is IPhoneCameraDevice openDevice)
                {
                    lastPicture = await TakePictureAsync(openDevice, token).ConfigureAwait(false) ?? lastPicture;
                    if (lastPicture != null)
                    {
                        lastSentAt = Environment.TickCount64;
                        return lastPicture;
                    }
                }
                else if (lastPicture != null && Environment.TickCount64 - lastSentAt >= ResendMilliseconds)
                {
                    lastSentAt = Environment.TickCount64;
                    return lastPicture;
                }

                await Task.Delay(PollMilliseconds, token).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// The capture server gives up after a few exceptions, so they stay here.
        /// </summary>
        private async Task<byte[]?> TakePictureAsync(IPhoneCameraDevice openDevice, CancellationToken token)
        {
            try
            {
                return await openDevice.CaptureAsync(isInCall ? CallLongerSide : LongerSide, Compress, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (lastError != ex.Message)
                {
                    lastError = ex.Message;
                    ErrorOccurred?.Invoke(this, new ExceptionEventArgs(ex));
                }

                return null;
            }
        }

        private void Server_ErrorOccurred(object? sender, ExceptionEventArgs e)
        {
            ErrorOccurred?.Invoke(this, e);
        }
    }
}
