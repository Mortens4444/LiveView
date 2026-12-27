using Database.Models;
using Database.Services;
using LiveView.Core.Services.MotionRecording;
using LiveView.Recording;
using System.Globalization;
using System.Text;
using System.Threading.Channels;

namespace LiveView.WebApi.Services
{
    /// <summary>
    /// Passes the MJPEG stream of a camera on to a phone. As in the camera windows, it comes from the recorder service when that serves the camera
    /// (the camera sends its stream only once), otherwise from the camera itself. The phone never gets the address or the password of the camera.
    /// </summary>
    public sealed class LiveCameraStream
    {
        public const string ContentType = "multipart/x-mixed-replace; boundary=" + Boundary;

        private const string Boundary = "frame";
        private static readonly byte[] CrLf = { 13, 10 };

        private readonly Func<Camera, RecorderStreamSource?> getRecorderSource;

        /// <param name="getRecorderSource">The stream of the camera through the recorder, null when the recorder does not serve it.</param>
        public LiveCameraStream(Func<Camera, RecorderStreamSource?> getRecorderSource)
        {
            this.getRecorderSource = getRecorderSource;
        }

        /// <summary>Only HTTP(S) MJPEG streams can be shown on a phone: there is no transcoding (RTSP, the SDK of a camera or a video server).</summary>
        public static bool CanView(Camera camera) => CameraStreamReader.IsMjpegStream(CameraUrl.Resolve(camera.StreamUrl, camera));

        /// <summary>Opens the stream of the camera. Throws HttpRequestException, IOException or InvalidDataException when it cannot be opened.</summary>
        public async Task<Connection> OpenAsync(Camera camera, CancellationToken cancellationToken)
        {
            // It may wait for the camera list of the recorder.
            var source = await Task.Run(() => getRecorderSource(camera), cancellationToken).ConfigureAwait(false);
            var uri = new Uri(source?.Url ?? CameraUrl.Resolve(camera.StreamUrl, camera));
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

                return new Connection(client, response, await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false));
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
            private readonly HttpClient client;
            private readonly HttpResponseMessage response;
            private readonly Stream stream;

            internal Connection(HttpClient client, HttpResponseMessage response, Stream stream)
            {
                this.client = client;
                this.response = response;
                this.stream = stream;
            }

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
                    await foreach (var jpeg in newest.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                    {
                        var length = jpeg.Length.ToString(CultureInfo.InvariantCulture);
                        await output.WriteAsync(Encoding.ASCII.GetBytes($"--{Boundary}\r\nContent-Type: image/jpeg\r\nContent-Length: {length}\r\n\r\n"), cancellationToken).ConfigureAwait(false);
                        await output.WriteAsync(jpeg, cancellationToken).ConfigureAwait(false);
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
                stream.Dispose();
                response.Dispose();
                client.Dispose();
            }

            private async Task ReadAsync(ChannelWriter<byte[]> newest, CancellationTokenSource stop)
            {
                try
                {
                    // Pushed forward by every image: a stream that stops sending is closed, and the phone opens it again.
                    stop.CancelAfter(CameraStreamReader.StallTimeout);
                    await MjpegFrameReader.ReadFramesAsync(stream, jpeg =>
                    {
                        stop.CancelAfter(CameraStreamReader.StallTimeout);
                        newest.TryWrite(jpeg);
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
