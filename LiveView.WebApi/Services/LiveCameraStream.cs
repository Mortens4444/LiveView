using Database.Enums;
using Database.Models;
using Database.Services;
using LiveView.Core.Services.MotionRecording;
using LiveView.Core.Services.Net;
using LiveView.Recording;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading.Channels;

namespace LiveView.WebApi.Services
{
    /// <summary>
    /// Passes the pictures of a camera on to a phone: the MJPEG or the RTSP stream of a camera, or the pictures of a video source (e.g. a webcam) of an agent.
    /// As in the camera windows, the stream of a camera comes from the recorder service when that serves the camera (the camera sends its stream only once),
    /// otherwise from the camera itself: an RTSP stream is changed to JPEG pictures by an ffmpeg of its own for every phone that watches it.
    /// The phone never gets the address or the password of the camera.
    /// </summary>
    public sealed class LiveCameraStream
    {
        public const string ContentType = "multipart/x-mixed-replace; boundary=" + Boundary;

        private const string Boundary = "frame";
        private static readonly byte[] CrLf = { 13, 10 };

        private readonly Func<Camera, RecorderStreamSource?> getRecorderSource;
        private readonly Func<string> getAgentPassword;
        private readonly Func<RecorderCamera, ProcessStartInfo> createRtspProcess;

        /// <summary>The RTSP URL (by the id of the camera) whose login the camera refused.</summary>
        private readonly ConcurrentDictionary<int, string> refusedRtspUrls = new();

        /// <param name="getRecorderSource">The stream of the camera through the recorder, null when the recorder does not serve it.</param>
        /// <param name="getAgentPassword">The camera stream password: the agents send their picture only to those who know it.</param>
        /// <param name="createRtspProcess">Another program than ffmpeg for the tests.</param>
        public LiveCameraStream(Func<Camera, RecorderStreamSource?> getRecorderSource, Func<string> getAgentPassword, Func<RecorderCamera, ProcessStartInfo>? createRtspProcess = null)
        {
            this.getRecorderSource = getRecorderSource;
            this.getAgentPassword = getAgentPassword;
            this.createRtspProcess = createRtspProcess ?? CreateRtspProcess;
        }

        /// <summary>
        /// The pictures of the agents, the HTTP(S) MJPEG streams, the RTSP streams and a Kinect can be shown on a phone; the cameras that only the SDK of a camera
        /// or a video server can read cannot.
        /// </summary>
        /// <param name="videoSource">See <see cref="AgentVideoSource.Find"/>.</param>
        public static bool CanView(Camera camera, AgentVideoSource? videoSource)
        {
            return videoSource != null || (camera.FullscreenMode != CameraMode.VideoSource && CameraStreamReader.CanRead(CameraUrl.Resolve(camera.StreamUrl, camera)));
        }

        /// <summary>
        /// ffmpeg.exe is next to LiveView, which keeps the web server in a folder of its own. It runs as the user of LiveView, as the ffmpeg of the maps does:
        /// that user can see its arguments, which hold the password of the camera.
        /// </summary>
        private static ProcessStartInfo CreateRtspProcess(RecorderCamera camera)
        {
            var folder = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            var parent = Path.GetDirectoryName(folder);
            return RtspStream.CreateStartInfo(camera, parent == null || File.Exists(Path.Combine(folder, RtspStream.WindowsProgram)) ? folder : parent);
        }

        /// <summary>Opens the stream of the camera. Throws HttpRequestException, IOException or InvalidDataException when it cannot be opened.</summary>
        public Task<Connection> OpenAsync(Camera camera, AgentVideoSource? videoSource, CancellationToken cancellationToken)
        {
            return videoSource == null ? OpenCameraAsync(camera, cancellationToken) : OpenVideoSourceAsync(videoSource, cancellationToken);
        }

        private async Task<Connection> OpenVideoSourceAsync(AgentVideoSource videoSource, CancellationToken cancellationToken)
        {
            var client = new EncodedPictureClient(videoSource.ServerIp, videoSource.Port, getAgentPassword());
            try
            {
                // It blocks until the agent answers.
                await Task.Run(() => client.Start(), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                client.Dispose();
                if (ex is OperationCanceledException)
                {
                    throw;
                }

                throw new IOException($"The agent cannot be reached: {ex.Message}", ex);
            }

            return new Connection(async (show, token) =>
            {
                client.PictureArrived += show;
                await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(false);
            }, client);
        }

        /// <summary>
        /// The camera is read by ffmpeg until the phone closes it. A camera that refused the login is not asked again before its URL, username or password changes
        /// or the web server restarts: a phone opens a lost stream again and again, and many cameras lock themselves after a few refused logins.
        /// </summary>
        private Connection OpenRtsp(int cameraId, string url)
        {
            const string refused = "The camera refuses the username or the password.";
            if (refusedRtspUrls.TryGetValue(cameraId, out var refusedUrl) && refusedUrl == url)
            {
                throw new IOException(refused);
            }

            var startInfo = createRtspProcess(new RecorderCamera { Id = cameraId, Url = url });
            return new Connection(async (show, token) =>
            {
                try
                {
                    await RtspStream.ReadAsync(startInfo, show, token).ConfigureAwait(false);
                }
                catch (UnauthorizedAccessException ex)
                {
                    refusedRtspUrls[cameraId] = url;
                    throw new IOException(refused, ex);
                }
            })
            {
                FirstPictureTimeout = RtspStream.FirstImageTimeout
            };
        }

        private async Task<Connection> OpenCameraAsync(Camera camera, CancellationToken cancellationToken)
        {
            // It may wait for the camera list of the recorder.
            var source = await Task.Run(() => getRecorderSource(camera), cancellationToken).ConfigureAwait(false);
            if (source == null && KinectCamera.IsKinect(camera.StreamUrl))
            {
                throw new IOException("A Kinect can be watched only through the recorder, and the recorder does not serve it.");
            }

            var url = CameraUrl.Resolve(camera.StreamUrl, camera);
            if (source == null && RtspStream.IsRtsp(url))
            {
                return OpenRtsp(camera.Id, url);
            }

            // The recorder sends the pictures of an RTSP camera as an MJPEG stream too.
            var uri = new Uri(source?.Url ?? url);
            var client = source == null ? CameraStreamReader.CreateHttpClient(uri) : RecorderHttpClient.Create(source.Recorder);
            HttpResponseMessage? response = null;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(CameraStreamReader.ConnectTimeout);
                try
                {
                    response = await client.GetAsync(CameraStreamReader.RemoveUserInfo(uri), HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new IOException("The camera did not answer in time.", ex);
                }

                response.EnsureSuccessStatusCode();
                var mediaType = response.Content.Headers.ContentType?.MediaType;
                if (!String.Equals(mediaType, "multipart/x-mixed-replace", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"Not an MJPEG stream, Content-Type: {mediaType ?? "missing"}.");
                }

                var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                return new Connection((show, token) => MjpegFrameReader.ReadFramesAsync(stream, show, token), stream, response, client);
            }
            catch
            {
                response?.Dispose();
                client.Dispose();
                throw;
            }
        }

        /// <summary>The open stream of a camera.</summary>
        public sealed class Connection : IDisposable
        {
            private readonly Func<Action<byte[]>, CancellationToken, Task> read;
            private readonly IDisposable[] resources;

            /// <param name="read">Gives every picture to its first parameter, until the camera closes the stream or the token is cancelled.</param>
            /// <param name="resources">Disposed with the connection, in this order.</param>
            internal Connection(Func<Action<byte[]>, CancellationToken, Task> read, params IDisposable[] resources)
            {
                this.read = read;
                this.resources = resources;
            }

            /// <summary>A stream that sends no picture for this long after it was opened is closed.</summary>
            internal TimeSpan FirstPictureTimeout { get; init; } = CameraStreamReader.StallTimeout;

            /// <summary>
            /// Sends the images until the camera stops sending them or the phone disconnects. A phone on a slow network skips images
            /// instead of falling behind: only the newest image waits for it.
            /// </summary>
            public async Task CopyToAsync(Stream output, CancellationToken cancellationToken)
            {
                var newest = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                var reading = ReadAsync(newest.Writer, stop);
                try
                {
                    await foreach (var picture in newest.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                    {
                        var length = picture.Length.ToString(CultureInfo.InvariantCulture);
                        await output.WriteAsync(Encoding.ASCII.GetBytes($"--{Boundary}\r\nContent-Type: {GetContentType(picture)}\r\nContent-Length: {length}\r\n\r\n"), cancellationToken).ConfigureAwait(false);
                        await output.WriteAsync(picture, cancellationToken).ConfigureAwait(false);
                        await output.WriteAsync(CrLf, cancellationToken).ConfigureAwait(false);
                        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    await stop.CancelAsync().ConfigureAwait(false);
                    await reading.ConfigureAwait(false);
                }
            }

            public void Dispose()
            {
                foreach (var resource in resources)
                {
                    resource.Dispose();
                }
            }

            /// <summary>The cameras send JPEG, the agents WebP or PNG too.</summary>
            private static string GetContentType(byte[] picture) => picture[0] switch
            {
                (byte)'R' => "image/webp",
                0x89 => "image/png",
                _ => "image/jpeg"
            };

            private async Task ReadAsync(ChannelWriter<byte[]> newest, CancellationTokenSource stop)
            {
                try
                {
                    // Pushed forward by every image: a stream that stops sending is closed, and the phone opens it again.
                    stop.CancelAfter(FirstPictureTimeout);
                    await read(picture =>
                    {
                        stop.CancelAfter(CameraStreamReader.StallTimeout);
                        newest.TryWrite(picture);
                    }, stop.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException || ex is HttpRequestException || ex is OperationCanceledException)
                {
                    // The camera closed the stream or stopped sending, or the phone disconnected.
                }
                finally
                {
                    newest.TryComplete();
                }
            }
        }
    }
}
