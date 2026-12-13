using Database.Models;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Shares the MJPEG streams that the motion recording reads with the camera windows, so a camera sends its stream only once:
    /// a second connection to the same camera halves the bandwidth of both, which a slow camera cannot afford.
    /// Listens on 127.0.0.1 on a free port. The camera windows started by this process find it through environment variables
    /// that the child processes inherit (see <see cref="GetStreamUrl"/>); a random token in the path keeps other local programs out.
    /// A viewer gets the newest image right after connecting, then every new one; a slow viewer skips images instead of falling behind.
    /// </summary>
    public sealed class MjpegRelay : IDisposable
    {
        public const string UrlEnvironmentVariable = "LIVEVIEW_MJPEG_RELAY_URL";
        public const string CamerasEnvironmentVariable = "LIVEVIEW_MJPEG_RELAY_CAMERAS";

        private const string Boundary = "frame";
        private const int MaxRequestSize = 8192;
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
        private static readonly byte[] CrLf = { 13, 10 };

        private readonly ILogger logger;
        private readonly ConcurrentDictionary<int, Feed> feeds = new ConcurrentDictionary<int, Feed>();
        private readonly string token = Guid.NewGuid().ToString("N");
        private readonly CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
        private TcpListener listener;
        private volatile int[] relayedCameraIds = Array.Empty<int>();

        public MjpegRelay(IEnumerable<int> cameraIds, ILogger logger)
        {
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            SetCameras(cameraIds);
        }

        /// <summary>
        /// The cameras whose streams are relayed from now on. Only the camera windows started afterwards notice the change
        /// (they read it at their start); a viewer of a camera that is no longer relayed gets no more images.
        /// </summary>
        public void SetCameras(IEnumerable<int> cameraIds)
        {
            if (cameraIds == null)
            {
                throw new ArgumentNullException(nameof(cameraIds));
            }

            var ids = cameraIds.Distinct().OrderBy(id => id).ToArray();
            foreach (var removed in feeds.Keys.Except(ids))
            {
                if (feeds.TryRemove(removed, out var feed))
                {
                    feed.Publish(null);
                }
            }

            foreach (var id in ids)
            {
                _ = feeds.GetOrAdd(id, _ => new Feed());
            }

            relayedCameraIds = ids;
            if (BaseUrl != null)
            {
                Environment.SetEnvironmentVariable(CamerasEnvironmentVariable, String.Join(",", ids));
            }
        }

        /// <summary>http://127.0.0.1:port/token/, the stream of a camera is at camera/{id} under it. Null until <see cref="Start"/>.</summary>
        public string BaseUrl { get; private set; }

        /// <summary>Starts listening and publishes the address to the processes started from now on.</summary>
        public void Start()
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            BaseUrl = String.Format(CultureInfo.InvariantCulture, "http://127.0.0.1:{0}/{1}/", port, token);

            Environment.SetEnvironmentVariable(UrlEnvironmentVariable, BaseUrl);
            Environment.SetEnvironmentVariable(CamerasEnvironmentVariable, String.Join(",", relayedCameraIds));

            var cancellationToken = cancellationTokenSource.Token;
            _ = Task.Run(() => AcceptAsync(cancellationToken));
            logger.LogInformation($"MJPEG relay of the recorded cameras listens on 127.0.0.1:{port}.");
        }

        /// <summary>A new image of the camera; the viewers get it as it is (it must not be changed afterwards).</summary>
        public void Publish(int cameraId, byte[] jpeg)
        {
            if (feeds.TryGetValue(cameraId, out var feed))
            {
                feed.Publish(jpeg);
            }
        }

        /// <summary>The stream of the camera is lost: a viewer connecting now must not get the last, outdated image.</summary>
        public void Reset(int cameraId)
        {
            Publish(cameraId, null);
        }

        /// <summary>
        /// The URL a camera window opens: the relay when the process that started this one relays the stream of <paramref name="camera"/>,
        /// otherwise <paramref name="url"/>. Only the camera's own stream URL is replaced, other sources (video sources, endpoints) are not.
        /// </summary>
        public static string GetStreamUrl(Camera camera, string url)
        {
            if (camera == null || String.IsNullOrEmpty(url) || !String.Equals(url, camera.StreamUrl, StringComparison.Ordinal))
            {
                return url;
            }

            var relayUrl = Environment.GetEnvironmentVariable(UrlEnvironmentVariable);
            var relayedCameras = Environment.GetEnvironmentVariable(CamerasEnvironmentVariable);
            if (String.IsNullOrEmpty(relayUrl) || String.IsNullOrEmpty(relayedCameras))
            {
                return url;
            }

            var cameraId = camera.Id.ToString(CultureInfo.InvariantCulture);
            return relayedCameras.Split(',').Any(id => id.Trim() == cameraId) ? $"{relayUrl}camera/{cameraId}" : url;
        }

        public void Dispose()
        {
            cancellationTokenSource.Cancel();
            listener?.Stop();
            if (Environment.GetEnvironmentVariable(UrlEnvironmentVariable) == BaseUrl)
            {
                Environment.SetEnvironmentVariable(UrlEnvironmentVariable, null);
                Environment.SetEnvironmentVariable(CamerasEnvironmentVariable, null);
            }
        }

        private async Task AcceptAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                }
                catch (Exception) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (SocketException ex)
                {
                    logger.LogWarning($"MJPEG relay: accepting a viewer failed: {ex.Message}");
                    continue;
                }

                _ = Task.Run(() => ServeAsync(client, cancellationToken));
            }
        }

        private async Task ServeAsync(TcpClient client, CancellationToken cancellationToken)
        {
            using (client)
            {
                try
                {
                    client.NoDelay = true;
                    var stream = client.GetStream();
                    var path = await ReadRequestPathAsync(stream, cancellationToken).ConfigureAwait(false);
                    if (!TryGetFeed(path, out var feed))
                    {
                        await WriteAsync(stream, "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", cancellationToken).ConfigureAwait(false);
                        return;
                    }

                    await WriteAsync(stream, $"HTTP/1.1 200 OK\r\nContent-Type: multipart/x-mixed-replace; boundary={Boundary}\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n", cancellationToken).ConfigureAwait(false);

                    // The viewer sends nothing after the request: a completed read means it closed the connection.
                    var closed = stream.ReadAsync(new byte[1], 0, 1, cancellationToken);
                    byte[] sent = null;
                    while (!cancellationToken.IsCancellationRequested)
                    {
                        var frame = feed.Get(out var changed);
                        if (frame != null && !ReferenceEquals(frame, sent))
                        {
                            await WriteAsync(stream, $"--{Boundary}\r\nContent-Type: image/jpeg\r\nContent-Length: {frame.Length.ToString(CultureInfo.InvariantCulture)}\r\n\r\n", cancellationToken).ConfigureAwait(false);
                            await stream.WriteAsync(frame, 0, frame.Length, cancellationToken).ConfigureAwait(false);
                            await stream.WriteAsync(CrLf, 0, CrLf.Length, cancellationToken).ConfigureAwait(false);
                            sent = frame;
                        }

                        if (await Task.WhenAny(changed, closed).ConfigureAwait(false) == closed)
                        {
                            break;
                        }
                    }
                }
                catch (Exception ex) when (ex is System.IO.IOException || ex is SocketException || ex is OperationCanceledException || ex is ObjectDisposedException)
                {
                    // The viewer closed the connection, or the relay stops.
                }
            }
        }

        private bool TryGetFeed(string path, out Feed feed)
        {
            feed = null;
            var prefix = $"/{token}/camera/";
            return path != null
                && path.StartsWith(prefix, StringComparison.Ordinal)
                && Int32.TryParse(path.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var cameraId)
                && feeds.TryGetValue(cameraId, out feed);
        }

        /// <summary>Reads the request headers and returns the path of the request line ("GET /path HTTP/1.1"), or null.</summary>
        private static async Task<string> ReadRequestPathAsync(NetworkStream stream, CancellationToken cancellationToken)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(RequestTimeout);
                var buffer = new byte[MaxRequestSize];
                var total = 0;
                while (total < buffer.Length)
                {
                    var read = await stream.ReadAsync(buffer, total, buffer.Length - total, timeout.Token).ConfigureAwait(false);
                    if (read == 0)
                    {
                        return null;
                    }

                    total += read;
                    var request = Encoding.ASCII.GetString(buffer, 0, total);
                    if (request.IndexOf("\r\n\r\n", StringComparison.Ordinal) >= 0)
                    {
                        var requestLine = request.Substring(0, request.IndexOf("\r\n", StringComparison.Ordinal)).Split(' ');
                        return requestLine.Length == 3 && requestLine[0] == "GET" ? requestLine[1] : null;
                    }
                }

                return null;
            }
        }

        private static Task WriteAsync(NetworkStream stream, string text, CancellationToken cancellationToken)
        {
            var bytes = Encoding.ASCII.GetBytes(text);
            return stream.WriteAsync(bytes, 0, bytes.Length, cancellationToken);
        }

        /// <summary>The newest image of one camera, and a task that completes when it changes.</summary>
        private sealed class Feed
        {
            private readonly object sync = new object();
            private byte[] frame;
            private TaskCompletionSource<bool> changed = NewSignal();

            public void Publish(byte[] newFrame)
            {
                TaskCompletionSource<bool> previous;
                lock (sync)
                {
                    frame = newFrame;
                    previous = changed;
                    changed = NewSignal();
                }

                previous.TrySetResult(true);
            }

            public byte[] Get(out Task changedTask)
            {
                lock (sync)
                {
                    changedTask = changed.Task;
                    return frame;
                }
            }

            private static TaskCompletionSource<bool> NewSignal()
            {
                return new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
    }
}
