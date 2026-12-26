using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recording
{
    /// <summary>
    /// Reads the MJPEG stream of one camera, independently of the camera windows, and passes every image to the <see cref="CameraStreamServer"/>
    /// (the camera windows of every computer watch it from there, so the camera sends its stream only once) and, when the camera is recorded,
    /// to its <see cref="CameraMotionRecorder"/>. The stream is reopened after every error, and when it stops sending images.
    /// </summary>
    public sealed class CameraStreamReader
    {
        public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(15);
        public static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

        private readonly RecorderCamera camera;
        private readonly ILogger logger;
        private readonly CameraStreamServer streamServer;
        private bool streamFailing;
        private bool connectedOnce;

        /// <param name="streamServer">Gets every image for the camera windows; null: nobody watches through this reader.</param>
        /// <param name="recorder">Records the motion; null: the camera is only shown.</param>
        public CameraStreamReader(RecorderCamera camera, ILogger logger, CameraStreamServer streamServer = null, CameraMotionRecorder recorder = null)
        {
            this.camera = camera ?? throw new ArgumentNullException(nameof(camera));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.streamServer = streamServer;
            Recorder = recorder;
        }

        public RecorderCamera Camera => camera;

        /// <summary>The motion recording of the camera, null when the camera is only shown.</summary>
        public CameraMotionRecorder Recorder { get; }

        /// <summary>UTC time of the last image of the stream, null before the first one.</summary>
        public DateTime? LastImageTime { get; private set; }

        private string CameraDescription => camera.Description;

        private string Activity => Recorder != null ? "Motion recording" : "Stream";

        /// <summary>Only HTTP(S) MJPEG streams can be read (and recorded).</summary>
        public static bool IsMjpegStream(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            if (!IsMjpegStream(camera.Url))
            {
                logger.LogWarning($"{Activity} of camera {CameraDescription} is skipped: its stream URL is not an HTTP(S) MJPEG stream.");
                return;
            }

            var uri = new Uri(camera.Url);
            using (var httpClient = CreateHttpClient(uri, camera.UserName, camera.Password))
            {
                var requestUri = RemoveUserInfo(uri);
                while (!cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        await ReceiveAsync(httpClient, requestUri, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        break;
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
            }

            OnStreamLost();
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

                    logger.LogInformation(connectedOnce
                        ? $"{Activity} of camera {CameraDescription} receives the stream again."
                        : $"{Activity} of camera {CameraDescription} started.");
                    connectedOnce = true;
                    // The next outage is logged again.
                    streamFailing = false;

                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        // The watchdog is pushed forward by every image: a stream that stops sending is reopened.
                        watchdog.CancelAfter(StallTimeout);
                        await MjpegFrameReader.ReadFramesAsync(stream, jpeg =>
                        {
                            watchdog.CancelAfter(StallTimeout);
                            LastImageTime = DateTime.UtcNow;
                            streamServer?.Publish(camera.Id, jpeg);
                            Recorder?.ProcessFrame(jpeg);
                        }, watchdog.Token).ConfigureAwait(false);
                    }
                }
            }

            throw new EndOfStreamException("the camera closed the stream");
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
