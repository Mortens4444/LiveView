using Microsoft.Extensions.Logging;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recording
{
    /// <summary>
    /// Serves the MJPEG streams that the recorder reads from the cameras to the camera windows of this and other computers, so a camera
    /// sends its stream only once: a second connection to the same camera halves the bandwidth of both, which a slow camera cannot afford.
    /// <list type="bullet">
    /// <item>HTTPS only (TLS with the certificate of the recorder; the clients pin its SHA-256 hash, see <see cref="CertificateHash"/>).</item>
    /// <item>HTTP Basic authentication with the user <see cref="UserName"/> and the access key of the recorder; anything else gets 401.</item>
    /// <item><c>GET /camera/{id}</c>: multipart/x-mixed-replace MJPEG. A viewer gets the newest image right after connecting, then every new one;
    /// a slow viewer skips images instead of falling behind.</item>
    /// <item><c>GET /camera/{id}/replay</c>: the same, but it starts with the images of the last <see cref="ReplayDuration"/>, played faster until the viewer
    /// reaches the newest image: a motion window that opens after the motion started shows its beginning too.</item>
    /// <item><c>GET /status</c>: JSON from <see cref="StatusProvider"/>. <c>POST /reload</c>: raises <see cref="ReloadRequested"/>.</item>
    /// <item><c>PUT /camera/{id}/settings</c>: a <see cref="RecorderCameraSettings"/> as JSON for <see cref="ChangeCamera"/>. 204, or 409 with the reason as plain text.</item>
    /// </list>
    /// </summary>
    public sealed class CameraStreamServer : IDisposable
    {
        public const string UserName = "liveview";

        /// <summary>How far back a replay starts.</summary>
        public static readonly TimeSpan ReplayDuration = TimeSpan.FromSeconds(3);

        private const string ReplaySuffix = "/replay";

        /// <summary>The replay is played this many times faster than the images arrived.</summary>
        private const double ReplaySpeed = 4;

        /// <summary>At most this much is kept of the images of a camera for the replay.</summary>
        private const long MaxReplayBytes = 32L << 20;

        /// <summary>A viewer too slow to catch up goes on with the newest image after this time.</summary>
        private static readonly TimeSpan MaxReplayTime = TimeSpan.FromSeconds(15);

        /// <summary>The longest wait between two replayed images (a slow camera, or a gap in its stream).</summary>
        private static readonly TimeSpan MaxReplayWait = TimeSpan.FromSeconds(1);

        private const string Boundary = "frame";
        private const int MaxRequestSize = 8192;
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
        private static readonly byte[] CrLf = { 13, 10 };

        private readonly X509Certificate2 certificate;
        private readonly byte[] expectedCredentials;
        private readonly IPAddress address;
        private readonly int requestedPort;
        private readonly ILogger logger;
        private readonly ConcurrentDictionary<int, Feed> feeds = new ConcurrentDictionary<int, Feed>();
        private readonly CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();
        private TcpListener listener;

        /// <param name="certificate">The TLS certificate, with its private key.</param>
        /// <param name="accessKey">The password of <see cref="UserName"/>.</param>
        /// <param name="port">Zero: a free port, see <see cref="Port"/>.</param>
        public CameraStreamServer(X509Certificate2 certificate, string accessKey, ILogger logger, IPAddress address = null, int port = 0)
        {
            this.certificate = certificate ?? throw new ArgumentNullException(nameof(certificate));
            if (String.IsNullOrEmpty(accessKey))
            {
                throw new ArgumentException("The access key must be set.", nameof(accessKey));
            }

            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.address = address ?? IPAddress.Any;
            requestedPort = port;
            expectedCredentials = Encoding.UTF8.GetBytes($"{UserName}:{accessKey}");
            CertificateHash = GetCertificateHash(certificate);
        }

        /// <summary>A viewer connected to or disconnected from a camera; the argument is the camera id.</summary>
        public event EventHandler<int> ViewersChanged;

        /// <summary>A client asked the recorder to read the cameras and the settings again (POST /reload).</summary>
        public event EventHandler ReloadRequested;

        /// <summary>The body of GET /status (JSON).</summary>
        public Func<string> StatusProvider { get; set; }

        /// <summary>
        /// Changes a camera (by its id) in the settings of the recorder, or adds it. Returns null, or the reason why it cannot be done. It is called on a thread of the thread pool.
        /// </summary>
        public Func<int, RecorderCameraSettings, string> ChangeCamera { get; set; }

        /// <summary>The port it listens on, after <see cref="Start"/>.</summary>
        public int Port { get; private set; }

        /// <summary>SHA-256 hash of the certificate (uppercase hexadecimal), the clients accept only this certificate.</summary>
        public string CertificateHash { get; }

        public static string GetCertificateHash(X509Certificate certificate)
        {
            if (certificate == null)
            {
                throw new ArgumentNullException(nameof(certificate));
            }

            return Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));
        }

        public void Start()
        {
            // Every address: IPv6 and IPv4 too. A host name resolves to IPv6 addresses first, and an IPv4-only listener makes the clients
            // wait for each of them (until a timeout, when the firewall drops the packets) before they try the IPv4 address.
            if (address.Equals(IPAddress.Any) && Socket.OSSupportsIPv6)
            {
                listener = new TcpListener(IPAddress.IPv6Any, requestedPort);
                listener.Server.DualMode = true;
            }
            else
            {
                listener = new TcpListener(address, requestedPort);
            }

            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var cancellationToken = cancellationTokenSource.Token;
            _ = Task.Run(() => AcceptAsync(cancellationToken));
            logger.LogInformation($"Camera stream server listens on {address}:{Port} (TLS certificate {CertificateHash}).");
        }

        /// <summary>The cameras that can be viewed from now on; the viewers of a removed camera get no more images.</summary>
        public void SetCameras(IEnumerable<int> cameraIds)
        {
            if (cameraIds == null)
            {
                throw new ArgumentNullException(nameof(cameraIds));
            }

            var ids = cameraIds.Distinct().ToArray();
            foreach (var removed in feeds.Keys.Except(ids))
            {
                if (feeds.TryRemove(removed, out var feed))
                {
                    feed.Close();
                }
            }

            foreach (var id in ids)
            {
                _ = feeds.GetOrAdd(id, _ => new Feed());
            }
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

        public int GetViewerCount(int cameraId)
        {
            return feeds.TryGetValue(cameraId, out var feed) ? feed.Viewers : 0;
        }

        public void Dispose()
        {
            cancellationTokenSource.Cancel();
            listener?.Stop();
            foreach (var feed in feeds.Values)
            {
                feed.Close();
            }
        }

        private async Task AcceptAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (SocketException ex)
                {
                    logger.LogWarning($"Camera stream server: accepting a client failed: {ex.Message}");
                    continue;
                }

                _ = Task.Run(() => ServeAsync(client, cancellationToken));
            }
        }

        private async Task ServeAsync(TcpClient client, CancellationToken cancellationToken)
        {
            var remote = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
            using (client)
            {
                try
                {
                    client.NoDelay = true;
                    using (var stream = new SslStream(client.GetStream(), false))
                    {
                        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                        {
                            timeout.CancelAfter(RequestTimeout);
                            await stream.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                            {
                                ServerCertificate = certificate,
                                ClientCertificateRequired = false,
                                CertificateRevocationCheckMode = X509RevocationMode.NoCheck
                            }, timeout.Token).ConfigureAwait(false);
                        }

                        var request = await ReadRequestAsync(stream, cancellationToken).ConfigureAwait(false);
                        if (request == null)
                        {
                            return;
                        }

                        if (!IsAuthorized(request))
                        {
                            logger.LogWarning($"Camera stream server: unauthorized request from {remote} ({request.Method} {request.Path}).");
                            await WriteAsync(stream, "HTTP/1.1 401 Unauthorized\r\nWWW-Authenticate: Basic realm=\"LiveView Recorder\", charset=\"UTF-8\"\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", cancellationToken).ConfigureAwait(false);
                            return;
                        }

                        await RouteAsync(stream, request, remote, cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is SocketException || ex is OperationCanceledException || ex is ObjectDisposedException || ex is AuthenticationException)
                {
                    // The client closed the connection, failed the TLS handshake, or the server stops.
                }
            }
        }

        private async Task RouteAsync(SslStream stream, Request request, string remote, CancellationToken cancellationToken)
        {
            const string cameraPrefix = "/camera/";
            const string settingsSuffix = "/settings";
            var replay = request.Path.EndsWith(ReplaySuffix, StringComparison.Ordinal);
            var path = replay ? request.Path.Substring(0, request.Path.Length - ReplaySuffix.Length) : request.Path;
            if (request.Method == "GET" && path.StartsWith(cameraPrefix, StringComparison.Ordinal)
                && Int32.TryParse(path.Substring(cameraPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var cameraId)
                && feeds.TryGetValue(cameraId, out var feed))
            {
                await ServeCameraAsync(stream, cameraId, feed, replay, remote, cancellationToken).ConfigureAwait(false);
            }
            else if (request.Method == "PUT" && ChangeCamera != null && request.Path.StartsWith(cameraPrefix, StringComparison.Ordinal) && request.Path.EndsWith(settingsSuffix, StringComparison.Ordinal)
                && Int32.TryParse(request.Path.AsSpan(cameraPrefix.Length)[..^settingsSuffix.Length], NumberStyles.None, CultureInfo.InvariantCulture, out var changedCameraId))
            {
                logger.LogInformation($"Camera stream server: change of the settings of camera {changedCameraId.ToString(CultureInfo.InvariantCulture)} requested by {remote}.");
                await ChangeCameraAsync(stream, changedCameraId, request.Body, cancellationToken).ConfigureAwait(false);
            }
            else if (request.Method == "GET" && request.Path == "/status")
            {
                var body = Encoding.UTF8.GetBytes(StatusProvider?.Invoke() ?? "{}");
                await WriteAsync(stream, $"HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {body.Length.ToString(CultureInfo.InvariantCulture)}\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n", cancellationToken).ConfigureAwait(false);
                await stream.WriteAsync(body, 0, body.Length, cancellationToken).ConfigureAwait(false);
            }
            else if (request.Method == "POST" && request.Path == "/reload")
            {
                logger.LogInformation($"Camera stream server: reload requested by {remote}.");
                await WriteAsync(stream, "HTTP/1.1 202 Accepted\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", cancellationToken).ConfigureAwait(false);
                ReloadRequested?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                await WriteAsync(stream, "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task ChangeCameraAsync(SslStream stream, int cameraId, byte[] json, CancellationToken cancellationToken)
        {
            string error;
            try
            {
                var settings = JsonSerializer.Deserialize<RecorderCameraSettings>(json);
                error = settings == null ? "There are no settings in the request." : ChangeCamera(cameraId, settings);
            }
            catch (JsonException)
            {
                // Its message may hold a part of the request, with a password.
                error = "The request is not valid JSON.";
            }

            var body = Encoding.UTF8.GetBytes(error ?? String.Empty);
            await WriteAsync(stream, error == null
                ? "HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"
                : $"HTTP/1.1 409 Conflict\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: {body.Length.ToString(CultureInfo.InvariantCulture)}\r\nConnection: close\r\n\r\n", cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(body, 0, body.Length, cancellationToken).ConfigureAwait(false);
        }

        private async Task ServeCameraAsync(SslStream stream, int cameraId, Feed feed, bool replay, string remote, CancellationToken cancellationToken)
        {
            await WriteAsync(stream, $"HTTP/1.1 200 OK\r\nContent-Type: multipart/x-mixed-replace; boundary={Boundary}\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n", cancellationToken).ConfigureAwait(false);
            feed.AddViewer();
            logger.LogDebug($"Camera stream server: {remote} watches camera {cameraId}.");
            ViewersChanged?.Invoke(this, cameraId);
            try
            {
                // The viewer sends nothing after the request: a completed read means it closed the connection.
                var closed = stream.ReadAsync(new byte[1], 0, 1, cancellationToken);
                var sent = replay ? await ReplayAsync(stream, feed, closed, cancellationToken).ConfigureAwait(false) : null;
                while (!cancellationToken.IsCancellationRequested)
                {
                    var frame = feed.Get(out var changed, out var isClosed);
                    if (isClosed)
                    {
                        break;
                    }

                    if (frame != null && !ReferenceEquals(frame, sent))
                    {
                        await WriteFrameAsync(stream, frame, cancellationToken).ConfigureAwait(false);
                        sent = frame;
                    }

                    if (await Task.WhenAny(changed, closed).ConfigureAwait(false) == closed)
                    {
                        break;
                    }
                }
            }
            finally
            {
                feed.RemoveViewer();
                logger.LogDebug($"Camera stream server: {remote} stopped watching camera {cameraId}.");
                ViewersChanged?.Invoke(this, cameraId);
            }
        }

        /// <summary>
        /// Sends the images of the last <see cref="ReplayDuration"/> until the viewer reaches the newest one; returns the last image sent.
        /// A viewer too slow for every image gets fewer of them, so it reaches the present in the same time.
        /// </summary>
        private static async Task<byte[]> ReplayAsync(SslStream stream, Feed feed, Task closed, CancellationToken cancellationToken)
        {
            var started = Stopwatch.StartNew();
            var current = feed.GetNext(0, 0);
            byte[] sent = null;
            while (current != null && started.Elapsed < MaxReplayTime && !closed.IsCompleted)
            {
                var sending = Stopwatch.StartNew();
                await WriteFrameAsync(stream, current.Jpeg, cancellationToken).ConfigureAwait(false);
                sent = current.Jpeg;
                var next = feed.GetNext(current.Number, current.ArrivedAt + (long)(sending.ElapsedMilliseconds * ReplaySpeed));
                if (next != null)
                {
                    var wait = TimeSpan.FromMilliseconds((next.ArrivedAt - current.ArrivedAt) / ReplaySpeed);
                    wait = (wait < MaxReplayWait ? wait : MaxReplayWait) - sending.Elapsed;
                    if (wait > TimeSpan.Zero)
                    {
                        _ = await Task.WhenAny(Task.Delay(wait, cancellationToken), closed).ConfigureAwait(false);
                    }
                }

                current = next;
            }

            return sent;
        }

        private static async Task WriteFrameAsync(SslStream stream, byte[] frame, CancellationToken cancellationToken)
        {
            await WriteAsync(stream, $"--{Boundary}\r\nContent-Type: image/jpeg\r\nContent-Length: {frame.Length.ToString(CultureInfo.InvariantCulture)}\r\n\r\n", cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(frame, 0, frame.Length, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(CrLf, 0, CrLf.Length, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        private bool IsAuthorized(Request request)
        {
            if (!request.Headers.TryGetValue("Authorization", out var authorization)
                || !authorization.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            byte[] credentials;
            try
            {
                credentials = Convert.FromBase64String(authorization.Substring(6).Trim());
            }
            catch (FormatException)
            {
                return false;
            }

            return CryptographicOperations.FixedTimeEquals(credentials, expectedCredentials);
        }

        /// <summary>Reads the request line and the headers, and the body of a PUT; null when the client sent no valid request.</summary>
        private static async Task<Request> ReadRequestAsync(Stream stream, CancellationToken cancellationToken)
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
                    var text = Encoding.ASCII.GetString(buffer, 0, total);
                    var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    if (end >= 0)
                    {
                        var request = Request.Parse(text.Substring(0, end));
                        return request?.Method == "PUT" && !await ReadBodyAsync(stream, request, buffer.AsMemory(end + 4, total - end - 4), timeout.Token).ConfigureAwait(false) ? null : request;
                    }
                }

                return null;
            }
        }

        /// <param name="start">What arrived together with the headers.</param>
        private static async Task<bool> ReadBodyAsync(Stream stream, Request request, ReadOnlyMemory<byte> start, CancellationToken cancellationToken)
        {
            if (!request.Headers.TryGetValue("Content-Length", out var value) || !Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var length)
                || length > MaxRequestSize || start.Length > length)
            {
                return false;
            }

            request.Body = new byte[length];
            start.CopyTo(request.Body);
            for (var total = start.Length; total < length;)
            {
                var read = await stream.ReadAsync(request.Body, total, length - total, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return false;
                }

                total += read;
            }

            return true;
        }

        private static Task WriteAsync(Stream stream, string text, CancellationToken cancellationToken)
        {
            var bytes = Encoding.ASCII.GetBytes(text);
            return stream.WriteAsync(bytes, 0, bytes.Length, cancellationToken);
        }

        private sealed class Request
        {
            public string Method { get; private set; }

            public string Path { get; private set; }

            /// <summary>Only of a PUT.</summary>
            public byte[] Body { get; set; } = Array.Empty<byte>();

            public Dictionary<string, string> Headers { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public static Request Parse(string head)
            {
                var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
                var requestLine = lines[0].Split(' ');
                if (requestLine.Length != 3)
                {
                    return null;
                }

                var path = requestLine[1];
                var query = path.IndexOf('?');
                var request = new Request { Method = requestLine[0], Path = query >= 0 ? path.Substring(0, query) : path };
                foreach (var line in lines.Skip(1))
                {
                    var colon = line.IndexOf(':');
                    if (colon > 0)
                    {
                        request.Headers[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
                    }
                }

                return request;
            }
        }

        /// <summary>An image kept for the replay.</summary>
        private sealed class ReplayFrame
        {
            public ReplayFrame(long number, long arrivedAt, byte[] jpeg)
            {
                Number = number;
                ArrivedAt = arrivedAt;
                Jpeg = jpeg;
            }

            /// <summary>1, 2, 3...</summary>
            public long Number { get; }

            /// <summary><see cref="Environment.TickCount64"/> at its arrival.</summary>
            public long ArrivedAt { get; }

            public byte[] Jpeg { get; }
        }

        /// <summary>The newest image of one camera, a task that completes when it changes, the images of the last seconds, and the number of its viewers.</summary>
        private sealed class Feed
        {
            private readonly object sync = new object();
            private readonly Queue<ReplayFrame> replayFrames = new Queue<ReplayFrame>();
            private long replayBytes;
            private long lastNumber;
            private byte[] frame;
            private bool closed;
            private int viewers;
            private TaskCompletionSource<bool> changed = NewSignal();

            public int Viewers => Volatile.Read(ref viewers);

            public void AddViewer() => Interlocked.Increment(ref viewers);

            public void RemoveViewer() => Interlocked.Decrement(ref viewers);

            public void Publish(byte[] newFrame)
            {
                TaskCompletionSource<bool> previous;
                lock (sync)
                {
                    frame = newFrame;
                    Remember(newFrame);
                    previous = changed;
                    changed = NewSignal();
                }

                previous.TrySetResult(true);
            }

            /// <summary>The newest image that arrived until this time, but at least the next one after the image with this number; null when there is no newer one.</summary>
            public ReplayFrame GetNext(long number, long time)
            {
                lock (sync)
                {
                    return replayFrames.LastOrDefault(item => item.Number > number && item.ArrivedAt <= time) ?? replayFrames.FirstOrDefault(item => item.Number > number);
                }
            }

            /// <summary>Called under the lock. A lost stream (null) has nothing to replay.</summary>
            private void Remember(byte[] newFrame)
            {
                if (newFrame == null)
                {
                    replayFrames.Clear();
                    replayBytes = 0;
                    return;
                }

                var now = Environment.TickCount64;
                replayFrames.Enqueue(new ReplayFrame(++lastNumber, now, newFrame));
                replayBytes += newFrame.Length;
                while (replayFrames.Count > 1 && (replayBytes > MaxReplayBytes || now - replayFrames.Peek().ArrivedAt > ReplayDuration.TotalMilliseconds))
                {
                    replayBytes -= replayFrames.Dequeue().Jpeg.Length;
                }
            }

            /// <summary>The camera can no longer be viewed: its viewers are disconnected.</summary>
            public void Close()
            {
                lock (sync)
                {
                    closed = true;
                }

                Publish(null);
            }

            public byte[] Get(out Task changedTask, out bool isClosed)
            {
                lock (sync)
                {
                    changedTask = changed.Task;
                    isClosed = closed;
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
