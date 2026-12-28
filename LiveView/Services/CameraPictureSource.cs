using Database.Models;
using Database.Services;
using LiveView.Core.Services.MotionRecording;
using LiveView.Core.Services.Net;
using LiveView.Dto;
using LiveView.Recording;
using Microsoft.Extensions.Logging;
using Mtf.Network;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Services
{
    /// <summary>
    /// The latest picture of a camera, read in the background while somebody shows it (e.g. an object of the map). Everybody who shows the same camera
    /// shares one stream: many cameras cannot send it twice. Dispose it when the picture is not shown any more: the last one closes the stream.
    /// </summary>
    public sealed class CameraPictureSource : IDisposable
    {
        private static readonly Dictionary<string, Feed> Feeds = new Dictionary<string, Feed>();

        private readonly string key;
        private readonly Feed feed;
        private readonly CameraPicture still;
        private readonly string stillMessage;
        private bool disposed;

        private CameraPictureSource(string key, Feed feed)
        {
            this.key = key;
            this.feed = feed;
        }

        private CameraPictureSource(CameraPicture still, string stillMessage)
        {
            this.still = still;
            this.stillMessage = stillMessage;
        }

        /// <summary>The latest picture (JPEG, PNG or WebP), null when there is none: before the first one, and after the stream was lost (an old picture must not look live).</summary>
        public byte[] Latest => LatestWithTime?.Content;

        /// <summary>The latest picture with the time of its arrival (UTC), null when there is none.</summary>
        public CameraPicture LatestWithTime => feed == null ? still : feed.Latest;

        /// <summary>The text (not translated) that tells why there is no picture of the camera, null when there is one.</summary>
        public string Message => feed == null ? stillMessage : feed.Message;

        /// <summary>A picture that is shown instead of the one of the camera, no stream is opened.</summary>
        /// <param name="message">The text (not translated) that tells the reason.</param>
        public static CameraPictureSource FromPicture(byte[] picture, string message)
        {
            return new CameraPictureSource(new CameraPicture(picture, DateTime.UtcNow), message);
        }

        /// <summary>The stream of the camera: from the recorder when it serves the camera, otherwise from the camera itself.</summary>
        /// <param name="getRecorderSource">The stream of the camera through the recorder, null when the recorder does not serve it.</param>
        public static CameraPictureSource Open(Camera camera, Func<Camera, RecorderStreamSource> getRecorderSource, ILogger logger)
        {
            // A camera with changed properties needs a new stream, even while the old one is shown somewhere.
            var key = String.Join("\n", "camera", camera.Id, camera.StreamUrl, camera.IpAddress, camera.EncryptedUsername, camera.EncryptedPassword);
            return Open(key, () => new CameraFeed(camera, getRecorderSource, logger));
        }

        /// <summary>The video source (e.g. a webcam) of an agent.</summary>
        /// <param name="getPort">The port of the video source now, null when it is not registered.</param>
        /// <param name="getPassword">The camera stream password.</param>
        public static CameraPictureSource Open(string serverIp, string videoSourceName, Func<int?> getPort, Func<string> getPassword, ILogger logger)
        {
            return Open($"video source {serverIp} {videoSourceName}", () => new AgentFeed(serverIp, videoSourceName, getPort, getPassword, logger));
        }

        private static CameraPictureSource Open(string key, Func<Feed> createFeed)
        {
            lock (Feeds)
            {
                if (!Feeds.TryGetValue(key, out var feed))
                {
                    feed = createFeed();
                    Feeds.Add(key, feed);
                    feed.Start();
                }

                feed.ViewerCount++;
                return new CameraPictureSource(key, feed);
            }
        }

        public void Dispose()
        {
            lock (Feeds)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                if (feed == null)
                {
                    return;
                }

                if (--feed.ViewerCount == 0)
                {
                    Feeds.Remove(key);
                    feed.Stop();
                }
            }
        }

        /// <summary>Reads the pictures on a background thread and opens a lost stream again.</summary>
        private abstract class Feed
        {
            private const string Connecting = "The camera is connecting…";

            private readonly CancellationTokenSource stop = new CancellationTokenSource();
            private readonly ILogger logger;
            private readonly string name;
            private volatile CameraPicture latest;
            private volatile string message = Connecting;
            private bool failing;

            protected Feed(string name, ILogger logger)
            {
                this.name = name;
                this.logger = logger;
            }

            public CameraPicture Latest => latest;

            public string Message => latest == null ? message : null;

            /// <summary>Callers must hold the lock of <see cref="Feeds"/>.</summary>
            public int ViewerCount { get; set; }

            public void Start()
            {
                _ = Task.Run(() => RunAsync(stop.Token));
            }

            /// <summary>It does not wait for the reading to end. The token source is not disposed: the reading may still use it.</summary>
            public void Stop()
            {
                stop.Cancel();
            }

            /// <summary>Reads until the stream is lost.</summary>
            protected abstract Task ReadAsync(CancellationToken cancellationToken);

            protected void Show(byte[] picture)
            {
                latest = new CameraPicture(picture, DateTime.UtcNow);
                failing = false;
            }

            private async Task RunAsync(CancellationToken cancellationToken)
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        await ReadAsync(cancellationToken).ConfigureAwait(false);
                        OnLost("the stream has ended");
                    }
                    catch (LoginRefusedException)
                    {
                        // Not tried again: some cameras lock themselves after a few refused logins.
                        message = "The camera refused the username or the password.";
                        latest = null;
                        logger.LogWarning("The camera refused the login, its picture is not shown on the map: {Camera}", name);
                        return;
                    }
                    catch (Exception ex) when (!(ex is OutOfMemoryException))
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            return;
                        }

                        OnLost(ex is OperationCanceledException ? "no picture arrived in time" : ex.Message);
                    }

                    try
                    {
                        await Task.Delay(CameraStreamReader.ReconnectDelay, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }
            }

            private void OnLost(string reason)
            {
                message = "The camera does not send its picture.";
                latest = null;

                // Logged once per outage, not at every retry.
                if (!failing)
                {
                    failing = true;
                    logger.LogWarning("The picture of {Camera} is lost ({Reason}), it is opened again every {Delay} s.", name, reason, CameraStreamReader.ReconnectDelay.TotalSeconds);
                }
            }
        }

        private sealed class CameraFeed : Feed
        {
            private const int PicturesPerSecond = 5;

            private readonly Camera camera;
            private readonly Func<Camera, RecorderStreamSource> getRecorderSource;

            public CameraFeed(Camera camera, Func<Camera, RecorderStreamSource> getRecorderSource, ILogger logger)
                : base(camera.CameraName, logger)
            {
                this.camera = camera;
                this.getRecorderSource = getRecorderSource;
            }

            protected override async Task ReadAsync(CancellationToken cancellationToken)
            {
                // Asked again at every connection: the recorder may have been started or stopped meanwhile.
                var recorderSource = getRecorderSource(camera);
                var url = recorderSource?.Url ?? CameraUrl.Resolve(camera.StreamUrl, camera);
                if (String.IsNullOrWhiteSpace(url))
                {
                    throw new InvalidDataException("the camera has no stream URL");
                }

                if (!CameraStreamReader.IsMjpegStream(url) || !await ReadMjpegAsync(new Uri(url), recorderSource, cancellationToken).ConfigureAwait(false))
                {
                    await ReadWithFFmpegAsync(url, cancellationToken).ConfigureAwait(false);
                }
            }

            /// <returns>False when it is not an MJPEG stream.</returns>
            private async Task<bool> ReadMjpegAsync(Uri uri, RecorderStreamSource recorderSource, CancellationToken cancellationToken)
            {
                using (var client = recorderSource == null ? CameraStreamReader.CreateHttpClient(uri) : RecorderHttpClient.Create(recorderSource.Recorder, Timeout.InfiniteTimeSpan))
                using (var watchdog = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    watchdog.CancelAfter(CameraStreamReader.ConnectTimeout);
                    using (var response = await client.GetAsync(CameraStreamReader.RemoveUserInfo(uri), HttpCompletionOption.ResponseHeadersRead, watchdog.Token).ConfigureAwait(false))
                    {
                        if (recorderSource == null && (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden))
                        {
                            throw new LoginRefusedException();
                        }

                        response.EnsureSuccessStatusCode();
                        if (!String.Equals(response.Content.Headers.ContentType?.MediaType, "multipart/x-mixed-replace", StringComparison.OrdinalIgnoreCase))
                        {
                            return false;
                        }

                        using (var stream = await response.Content.ReadAsStreamAsync(watchdog.Token).ConfigureAwait(false))
                        {
                            await ReadPicturesAsync(stream, watchdog).ConfigureAwait(false);
                        }
                    }
                }

                return true;
            }

            /// <summary>The other streams (e.g. RTSP) are changed to JPEG pictures by ffmpeg.exe, it is next to LiveView.</summary>
            private async Task ReadWithFFmpegAsync(string url, CancellationToken cancellationToken)
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = "ffmpeg.exe",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                foreach (var argument in new[] { "-nostdin", "-loglevel", "error", "-i", url, "-an", "-vf", $"fps={PicturesPerSecond}", "-f", "image2pipe", "-c:v", "mjpeg", "-q:v", "5", "pipe:1" })
                {
                    startInfo.ArgumentList.Add(argument);
                }

                using (var process = new Process { StartInfo = startInfo })
                using (var watchdog = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    var loginRefused = false;

                    // The messages are not logged: they may hold the URL with the password.
                    process.ErrorDataReceived += (sender, e) => loginRefused |= e.Data != null && e.Data.Contains("401 Unauthorized", StringComparison.OrdinalIgnoreCase);
                    process.Start();
                    try
                    {
                        process.BeginErrorReadLine();
                        watchdog.CancelAfter(CameraStreamReader.StallTimeout);

                        // A pending read of the output only ends when the process does.
                        using (watchdog.Token.Register(() => Kill(process)))
                        {
                            await ReadPicturesAsync(process.StandardOutput.BaseStream, watchdog).ConfigureAwait(false);
                        }

                        watchdog.Token.ThrowIfCancellationRequested();
                        await process.WaitForExitAsync(watchdog.Token).ConfigureAwait(false);
                    }
                    finally
                    {
                        Kill(process);
                    }

                    if (loginRefused)
                    {
                        throw new LoginRefusedException();
                    }
                }
            }

            /// <summary>Every picture pushes the watchdog forward: a stream that stops sending is opened again.</summary>
            private Task ReadPicturesAsync(Stream stream, CancellationTokenSource watchdog)
            {
                watchdog.CancelAfter(CameraStreamReader.StallTimeout);
                return MjpegFrameReader.ReadFramesAsync(stream, jpeg =>
                {
                    watchdog.CancelAfter(CameraStreamReader.StallTimeout);
                    Show(jpeg);
                }, watchdog.Token);
            }

            private static void Kill(Process process)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is Win32Exception)
                {
                    // It has exited meanwhile.
                }
            }
        }

        private sealed class AgentFeed : Feed
        {
            private readonly string serverIp;
            private readonly Func<int?> getPort;
            private readonly Func<string> getPassword;

            public AgentFeed(string serverIp, string name, Func<int?> getPort, Func<string> getPassword, ILogger logger)
                : base($"{serverIp} - {name}", logger)
            {
                this.serverIp = serverIp;
                this.getPort = getPort;
                this.getPassword = getPassword;
            }

            protected override async Task ReadAsync(CancellationToken cancellationToken)
            {
                // Asked again at every connection: the agent has another port after its restart, e.g. when it is started by LiveView, just after the map was opened.
                var port = getPort() ?? throw new InvalidDataException("the video source is not registered");
                using (var watchdog = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                using (var client = new EncodedPictureClient(serverIp, port, getPassword()))
                {
                    client.PictureArrived += (sender, e) =>
                    {
                        watchdog.CancelAfter(CameraStreamReader.StallTimeout);
                        Show(client.Picture);
                    };
                    client.Start();
                    try
                    {
                        watchdog.CancelAfter(CameraStreamReader.StallTimeout);
                        await Task.Delay(Timeout.InfiniteTimeSpan, watchdog.Token).ConfigureAwait(false);
                    }
                    finally
                    {
                        client.Stop();
                    }
                }
            }
        }

        /// <summary>The pictures as the agent sent them: they are decoded only where they are shown.</summary>
        private sealed class EncodedPictureClient : VideoCaptureClient
        {
            public EncodedPictureClient(string serverIp, int serverPort, string password) : base(serverIp, serverPort)
            {
                Password = password;
            }

            public event EventHandler PictureArrived;

            public byte[] Picture { get; private set; }

            protected override void OnFrameArrived(byte[] fullImageData)
            {
                Picture = fullImageData;
                PictureArrived?.Invoke(this, EventArgs.Empty);
            }
        }

        private sealed class LoginRefusedException : Exception
        {
            public LoginRefusedException() : base("the camera refused the login")
            {
            }
        }
    }
}
