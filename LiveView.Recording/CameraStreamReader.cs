using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recording
{
    /// <summary>
    /// Reads the MJPEG or RTSP stream of one camera (or the Kinect of this computer), independently of the camera windows, and passes every image to the <see cref="CameraStreamServer"/>
    /// (the camera windows of every computer watch it from there, so the camera sends its stream only once) and, when the camera is recorded,
    /// to its <see cref="CameraMotionRecorder"/>. The stream is reopened after every error, and when it stops sending images.
    /// </summary>
    public sealed class CameraStreamReader
    {
        public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(15);
        public static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

        /// <summary>A Kinect without an image is asked again after this: so long may it take to stop the reader.</summary>
        private static readonly TimeSpan KinectReadTimeout = TimeSpan.FromMilliseconds(500);

        private readonly RecorderCamera camera;
        private readonly ILogger logger;
        private readonly CameraStreamServer streamServer;
        private readonly Func<IKinectCamera> kinectFactory;
        private readonly Func<RecorderCamera, ProcessStartInfo> createRtspProcess;
        private bool streamFailing;
        private bool connectedOnce;

        /// <param name="streamServer">Gets every image for the camera windows; null: nobody watches through this reader.</param>
        /// <param name="recorder">Records the motion; null: the camera is only shown.</param>
        /// <param name="kinectFactory">For a camera with the URL <see cref="KinectCamera.Url"/>; null: it cannot be read.</param>
        /// <param name="createRtspProcess">Another program than ffmpeg for the tests.</param>
        public CameraStreamReader(RecorderCamera camera, ILogger logger, CameraStreamServer streamServer = null, CameraMotionRecorder recorder = null, Func<IKinectCamera> kinectFactory = null,
            Func<RecorderCamera, ProcessStartInfo> createRtspProcess = null)
        {
            this.camera = camera ?? throw new ArgumentNullException(nameof(camera));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.streamServer = streamServer;
            this.kinectFactory = kinectFactory;
            this.createRtspProcess = createRtspProcess ?? RtspStream.CreateStartInfo;
            Recorder = recorder;
        }

        public RecorderCamera Camera => camera;

        /// <summary>The motion recording of the camera, null when the camera is only shown.</summary>
        public CameraMotionRecorder Recorder { get; }

        /// <summary>UTC time of the last image of the stream, null before the first one.</summary>
        public DateTime? LastImageTime { get; private set; }

        private string CameraDescription => camera.Description;

        private string Activity => Recorder != null ? "Motion recording" : "Stream";

        /// <summary>Only HTTP(S) MJPEG streams, RTSP streams and the Kinect of the recorder can be read (and recorded).</summary>
        public static bool CanRead(string url)
        {
            return IsMjpegStream(url) || RtspStream.IsRtsp(url) || KinectCamera.IsKinect(url);
        }

        public static bool IsMjpegStream(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            if (!CanRead(camera.Url))
            {
                logger.LogWarning($"{Activity} of camera {CameraDescription} is skipped: its stream URL is not an HTTP(S) MJPEG or an RTSP stream.");
                return;
            }

            if (KinectCamera.IsKinect(camera.Url))
            {
                await ReceiveAgainAndAgainAsync(() => Task.Run(() => ReceiveFromKinect(cancellationToken), CancellationToken.None), cancellationToken).ConfigureAwait(false);
                return;
            }

            if (RtspStream.IsRtsp(camera.Url))
            {
                await ReceiveAgainAndAgainAsync(() => ReceiveRtspAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
                return;
            }

            var uri = new Uri(camera.Url);
            using (var httpClient = CreateHttpClient(uri, camera.UserName, camera.Password))
            {
                var requestUri = RemoveUserInfo(uri);
                await ReceiveAgainAndAgainAsync(() => ReceiveAsync(httpClient, requestUri, cancellationToken), cancellationToken).ConfigureAwait(false);
            }
        }

        /// <param name="receive">Passes the images on until the stream is lost (then it throws an exception) or the cancellation.</param>
        private async Task ReceiveAgainAndAgainAsync(Func<Task> receive, CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await receive().ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (UnauthorizedAccessException ex)
                {
                    logger.LogError($"{Activity} of camera {CameraDescription} is stopped: {ex.Message}. It is not tried again until its settings change or the recorder restarts: the camera would lock itself.");
                    OnStreamLost();
                    return;
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is IOException || ex is InvalidDataException || ex is OperationCanceledException)
                {
                    // Logged once per outage, not at every retry.
                    if (!streamFailing)
                    {
                        var reason = ex is OperationCanceledException ? "the camera does not send images" : ex.Message;
                        logger.LogWarning($"{Activity} of camera {CameraDescription} lost the stream ({reason}), it is reopened every {ReconnectDelay.TotalSeconds:0} s.");
                        streamFailing = true;
                    }
                }

                OnStreamLost();
                try
                {
                    await Task.Delay(ReconnectDelay, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            OnStreamLost();
        }

        private Task ReceiveRtspAsync(CancellationToken cancellationToken)
        {
            var connected = false;
            return RtspStream.ReadAsync(createRtspProcess(camera), jpeg =>
            {
                if (!connected)
                {
                    connected = true;
                    OnConnected();
                }

                OnImage(jpeg);
            }, cancellationToken);
        }

        private void ReceiveFromKinect(CancellationToken cancellationToken)
        {
            using (var kinect = kinectFactory?.Invoke() ?? throw new IOException("this recorder cannot read a Kinect"))
            {
                kinect.Open();
                OnConnected();
                var sinceLastImage = Stopwatch.StartNew();
                while (!cancellationToken.IsCancellationRequested)
                {
                    var jpeg = kinect.Read(KinectReadTimeout);
                    if (jpeg != null)
                    {
                        sinceLastImage.Restart();
                        OnImage(jpeg);
                    }
                    else if (sinceLastImage.Elapsed >= StallTimeout)
                    {
                        throw new IOException("the Kinect does not send images");
                    }
                }
            }
        }

        private async Task ReceiveAsync(HttpClient httpClient, Uri requestUri, CancellationToken cancellationToken)
        {
            using (var watchdog = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                watchdog.CancelAfter(ConnectTimeout);
                using (var response = await httpClient.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, watchdog.Token).ConfigureAwait(false))
                {
                    response.EnsureSuccessStatusCode();
                    var mediaType = response.Content.Headers.ContentType?.MediaType ?? String.Empty;
                    if (mediaType.IndexOf("multipart/x-mixed-replace", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        throw new InvalidDataException($"not an MJPEG stream, Content-Type: {(mediaType.Length == 0 ? "missing" : mediaType)}");
                    }

                    OnConnected();
                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        // The watchdog is pushed forward by every image: a stream that stops sending is reopened.
                        watchdog.CancelAfter(StallTimeout);
                        await MjpegFrameReader.ReadFramesAsync(stream, jpeg =>
                        {
                            watchdog.CancelAfter(StallTimeout);
                            OnImage(jpeg);
                        }, watchdog.Token).ConfigureAwait(false);
                    }
                }
            }

            throw new EndOfStreamException("the camera closed the stream");
        }

        private void OnConnected()
        {
            logger.LogInformation(connectedOnce
                ? $"{Activity} of camera {CameraDescription} receives the stream again."
                : $"{Activity} of camera {CameraDescription} started.");
            connectedOnce = true;
            // The next outage is logged again.
            streamFailing = false;
        }

        private void OnImage(byte[] jpeg)
        {
            LastImageTime = DateTime.UtcNow;
            streamServer?.Publish(camera.Id, jpeg);
            Recorder?.ProcessFrame(jpeg);
        }

        private void OnStreamLost()
        {
            streamServer?.Reset(camera.Id);
            Recorder?.StreamLost();
        }

        /// <summary>
        /// The client that opens the stream of a camera. The credentials are taken from the URL (user:password@host) or from the camera;
        /// query string credentials stay in the URL.
        /// </summary>
        public static HttpClient CreateHttpClient(Uri uri, string cameraUserName = null, string cameraPassword = null)
        {
            var httpClient = new HttpClient { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
            string username = null;
            string password = null;
            if (!String.IsNullOrEmpty(uri.UserInfo))
            {
                var parts = uri.UserInfo.Split(new[] { ':' }, 2);
                username = Uri.UnescapeDataString(parts[0]);
                password = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : String.Empty;
            }
            else if (!String.IsNullOrEmpty(cameraUserName))
            {
                username = cameraUserName;
                password = cameraPassword ?? String.Empty;
            }

            if (!String.IsNullOrEmpty(username))
            {
                var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
                httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
            }
            return httpClient;
        }

        public static Uri RemoveUserInfo(Uri uri)
        {
            return String.IsNullOrEmpty(uri.UserInfo) ? uri : new UriBuilder(uri) { UserName = String.Empty, Password = String.Empty }.Uri;
        }
    }
}
