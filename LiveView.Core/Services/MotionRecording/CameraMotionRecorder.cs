using Database.Models;
using Database.Services.PasswordHashers;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Watches the MJPEG stream of one camera, independently of the camera windows: <see cref="MotionRecordingOptions.ImagesPerSecond"/> images
    /// per second are compared to the previous one, and while there is motion they are saved, together with the images before the motion
    /// and after its end. The images are saved as the camera sent them (no re-encoding).
    /// The stream is reopened after every error, and when it stops sending images.
    /// </summary>
    public sealed class CameraMotionRecorder
    {
        public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(15);
        public static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

        private readonly Camera camera;
        private readonly MotionRecordingOptions options;
        private readonly IMotionMeter motionMeter;
        private readonly ILogger logger;
        private readonly Func<DateTime> clock;
        private readonly MjpegRelay relay;
        private readonly TimeSpan sampleInterval;
        private readonly Queue<KeyValuePair<DateTime, byte[]>> imagesBeforeMotion = new Queue<KeyValuePair<DateTime, byte[]>>();

        private DateTime lastSampleTime = DateTime.MinValue;
        private bool motion;
        private int imagesAfterMotionLeft;
        private int savedImages;
        private string lastSaveError;

        /// <param name="relay">Gets every image of the stream for the camera windows, so they do not open a second connection to the camera.</param>
        public CameraMotionRecorder(Camera camera, MotionRecordingOptions options, IMotionMeter motionMeter, ILogger logger, Func<DateTime> clock = null, MjpegRelay relay = null)
        {
            this.camera = camera ?? throw new ArgumentNullException(nameof(camera));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            this.motionMeter = motionMeter ?? throw new ArgumentNullException(nameof(motionMeter));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.clock = clock ?? (() => DateTime.Now);
            this.relay = relay;
            sampleInterval = TimeSpan.FromSeconds(1 / options.ImagesPerSecond);
            RootFolder = options.GetFolder(camera);
            CameraFolder = Path.Combine(RootFolder, GetFolderName(camera));
        }

        /// <summary>The images of this camera are saved under this folder, in yyyy-MM-dd day folders.</summary>
        public string CameraFolder { get; }

        /// <summary>The folder that holds <see cref="CameraFolder"/> (the retention cleans it), see <see cref="MotionRecordingOptions.GetFolder"/>.</summary>
        public string RootFolder { get; }

        private string CameraDescription => $"'{camera.CameraName}' (id: {camera.Id})";

        /// <summary>Only HTTP(S) MJPEG streams can be recorded.</summary>
        public static bool IsMjpegStream(Camera camera)
        {
            return camera != null
                && Uri.TryCreate(camera.StreamUrl, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            if (!IsMjpegStream(camera))
            {
                logger.LogWarning($"Motion recording of camera {CameraDescription} is skipped: its stream URL is not an HTTP(S) MJPEG stream.");
                return;
            }

            var uri = new Uri(camera.StreamUrl);
            using (var httpClient = CreateHttpClient(uri))
            {
                var requestUri = RemoveUserInfo(uri);
                var failing = false;
                while (!cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        await ReceiveAsync(httpClient, requestUri, failing, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception ex) when (ex is HttpRequestException || ex is IOException || ex is InvalidDataException || ex is OperationCanceledException)
                    {
                        // Logged once per outage, not at every retry.
                        if (!failing)
                        {
                            var reason = ex is OperationCanceledException ? "the camera does not send images" : ex.Message;
                            logger.LogWarning($"Motion recording of camera {CameraDescription} lost the stream ({reason}), it is reopened every {ReconnectDelay.TotalSeconds:0} s.");
                            failing = true;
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

        /// <summary>Processes one image of the stream. Called for every image, only <see cref="MotionRecordingOptions.ImagesPerSecond"/> are used.</summary>
        public void ProcessFrame(byte[] jpeg)
        {
            var now = clock();
            if (now - lastSampleTime < sampleInterval)
            {
                return;
            }
            lastSampleTime = now;

            var changedPercent = motionMeter.Measure(jpeg);
            if (!changedPercent.HasValue)
            {
                return;
            }

            if (changedPercent.Value > options.MinimumChangedPercent)
            {
                if (!motion)
                {
                    motion = true;
                    savedImages = 0;
                    logger.LogInformation($"Motion on camera {CameraDescription} ({changedPercent.Value.ToString("0.0", CultureInfo.InvariantCulture)}% changed), images are saved to {CameraFolder}.");
                    while (imagesBeforeMotion.Count > 0)
                    {
                        Save(imagesBeforeMotion.Dequeue());
                    }
                }

                imagesAfterMotionLeft = options.ImagesAfterMotion;
                Save(new KeyValuePair<DateTime, byte[]>(now, jpeg));
            }
            else if (motion && imagesAfterMotionLeft > 0)
            {
                Save(new KeyValuePair<DateTime, byte[]>(now, jpeg));
                imagesAfterMotionLeft--;
                if (imagesAfterMotionLeft == 0)
                {
                    EndMotion();
                }
            }
            else
            {
                if (motion)
                {
                    EndMotion();
                }
                RememberImageBeforeMotion(new KeyValuePair<DateTime, byte[]>(now, jpeg));
            }
        }

        /// <summary>Camera name usable as a folder name (invalid characters replaced), or "Camera id" when it has no name.</summary>
        public static string GetFolderName(Camera camera)
        {
            if (camera == null)
            {
                throw new ArgumentNullException(nameof(camera));
            }

            var name = String.IsNullOrWhiteSpace(camera.CameraName) ? $"Camera {camera.Id}" : camera.CameraName.Trim();
            var invalidCharacters = Path.GetInvalidFileNameChars();
            return new String(name.Select(character => invalidCharacters.Contains(character) ? '_' : character).ToArray()).TrimEnd('.', ' ');
        }

        private async Task ReceiveAsync(HttpClient httpClient, Uri requestUri, bool reconnecting, CancellationToken cancellationToken)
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

                    logger.LogInformation(reconnecting
                        ? $"Motion recording of camera {CameraDescription} receives the stream again."
                        : $"Motion recording of camera {CameraDescription} started.");

                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        // The watchdog is pushed forward by every image: a stream that stops sending is reopened.
                        watchdog.CancelAfter(StallTimeout);
                        await MjpegFrameReader.ReadFramesAsync(stream, jpeg =>
                        {
                            watchdog.CancelAfter(StallTimeout);
                            relay?.Publish(camera.Id, jpeg);
                            ProcessFrame(jpeg);
                        }, watchdog.Token).ConfigureAwait(false);
                    }
                }
            }

            throw new EndOfStreamException("the camera closed the stream");
        }

        private void OnStreamLost()
        {
            relay?.Reset(camera.Id);
            if (motion)
            {
                EndMotion();
            }
            imagesBeforeMotion.Clear();
            motionMeter.Reset();
            lastSampleTime = DateTime.MinValue;
        }

        private void EndMotion()
        {
            motion = false;
            imagesAfterMotionLeft = 0;
            logger.LogInformation($"Motion on camera {CameraDescription} ended, {savedImages} images saved.");
        }

        private void RememberImageBeforeMotion(KeyValuePair<DateTime, byte[]> image)
        {
            if (options.ImagesBeforeMotion <= 0)
            {
                return;
            }

            imagesBeforeMotion.Enqueue(image);
            while (imagesBeforeMotion.Count > options.ImagesBeforeMotion)
            {
                imagesBeforeMotion.Dequeue();
            }
        }

        private void Save(KeyValuePair<DateTime, byte[]> image)
        {
            var dayFolder = Path.Combine(CameraFolder, image.Key.ToString(MotionRecordingRetention.DayFolderFormat, CultureInfo.InvariantCulture));
            var path = Path.Combine(dayFolder, image.Key.ToString("HH-mm-ss.fff", CultureInfo.InvariantCulture) + ".jpg");
            try
            {
                Directory.CreateDirectory(dayFolder);
                File.WriteAllBytes(path, image.Value);
                savedImages++;
                lastSaveError = null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // A full or missing disk is logged once, not for every image.
                if (lastSaveError != ex.Message)
                {
                    lastSaveError = ex.Message;
                    logger.LogError($"Motion recording of camera {CameraDescription} cannot save {path}: {ex.Message}");
                }
            }
        }

        /// <summary>The credentials are taken from the URL (user:password@host) or from the camera; query string credentials stay in the URL.</summary>
        private HttpClient CreateHttpClient(Uri uri)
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
            else if (!String.IsNullOrEmpty(camera.Username))
            {
                username = camera.Username;
                password = CameraPasswordCryptor.PasswordDecrypt(camera.EncryptedPassword);
            }

            if (!String.IsNullOrEmpty(username))
            {
                var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
                httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
            }
            return httpClient;
        }

        private static Uri RemoveUserInfo(Uri uri)
        {
            return String.IsNullOrEmpty(uri.UserInfo) ? uri : new UriBuilder(uri) { UserName = String.Empty, Password = String.Empty }.Uri;
        }
    }
}
