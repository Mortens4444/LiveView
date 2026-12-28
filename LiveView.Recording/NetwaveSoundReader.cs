using Microsoft.Extensions.Logging;
using System;
using System.Buffers.Binary;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recording
{
    /// <summary>
    /// Reads the microphone of a Netwave camera (Foscam FI89xx, Maginon IPC...). Its MJPEG stream has no sound: this is the protocol of the ActiveX viewer of the
    /// camera, on the port of its web page. One connection is for the commands (its packets begin with MO_O), and a second one brings the sound (MO_V).
    /// </summary>
    /// <remarks>
    /// The camera refuses every connection for half an hour after several refused logins, its picture too. So a refused login is not tried again
    /// until the settings of the camera change.
    /// </remarks>
    public sealed class NetwaveSoundReader
    {
        /// <summary>The samples per second of the sound (16-bit, mono).</summary>
        public const int SampleRate = 8000;

        private const string CommandConnection = "MO_O";
        private const string DataConnection = "MO_V";

        private const int HeaderLength = 23;
        private const int CodePosition = 4;
        private const int LengthPosition = 15;
        private const int MaxPacketLength = 1024 * 1024;

        // The commands of the command connection.
        private const ushort LoginRequest = 0;
        private const ushort LoginResponse = 1;
        private const ushort VerifyRequest = 2;
        private const ushort VerifyResponse = 3;
        private const ushort SoundStartRequest = 8;
        private const ushort SoundStartResponse = 9;
        private const ushort KeepAlive = 255;

        // The packets of the data connection.
        private const ushort DataLoginRequest = 0;
        private const ushort SoundData = 2;

        /// <summary>The username and the password have this many bytes, with a closing zero.</summary>
        private const int CredentialLength = 13;

        /// <summary>The time, the number, the date, the format and the length of the sound are before its data.</summary>
        private const int SoundDataPosition = 17;
        private const int SoundTimeUnitMilliseconds = 10;
        private const int SoundFormatPosition = 12;
        private const byte AdpcmFormat = 0;

        private static readonly TimeSpan KeepAliveInterval = TimeSpan.FromSeconds(30);

        private readonly RecorderCamera camera;
        private readonly Action<byte[], TimeSpan> received;
        private readonly ILogger logger;
        private bool failing;
        private bool connectedOnce;

        /// <param name="received">
        /// Gets every piece of the sound (16-bit little-endian samples, 40 ms) on a thread of the thread pool, and how late it is: the network, above all a Wi-Fi,
        /// delivers the pieces in groups.
        /// </param>
        public NetwaveSoundReader(RecorderCamera camera, Action<byte[], TimeSpan> received, ILogger logger)
        {
            this.camera = camera ?? throw new ArgumentNullException(nameof(camera));
            this.received = received ?? throw new ArgumentNullException(nameof(received));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>The wait before a lost connection is made again.</summary>
        public TimeSpan ReconnectDelay { get; set; } = CameraStreamReader.ReconnectDelay;

        /// <summary>UTC time of the last piece of the sound, null before the first one.</summary>
        public DateTime? LastSoundTime { get; private set; }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await ReceiveAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch (UnauthorizedAccessException ex)
                {
                    logger.LogError($"The sound of camera {camera.Description} is not recorded: {ex.Message} It is not tried again until the settings of the camera change: the camera would lock itself.");
                    return;
                }
                catch (Exception ex) when (ex is IOException || ex is SocketException || ex is InvalidDataException || ex is OperationCanceledException)
                {
                    // Logged once per outage, not at every retry.
                    if (!failing)
                    {
                        var reason = ex is OperationCanceledException ? "the camera does not send it" : ex.Message;
                        logger.LogWarning($"The sound of camera {camera.Description} is lost ({reason}), it is asked again every {ReconnectDelay.TotalSeconds:0} s. The picture is recorded without it.");
                        failing = true;
                    }
                }

                try
                {
                    await Task.Delay(ReconnectDelay, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        /// <summary>The credentials of the camera: from its settings, or from its URL (user:password@host, or user=...&amp;pwd=...).</summary>
        public static (string UserName, string Password) GetCredentials(RecorderCamera camera)
        {
            var uri = new Uri(camera.Url);
            if (!String.IsNullOrEmpty(uri.UserInfo))
            {
                var parts = uri.UserInfo.Split(new[] { ':' }, 2);
                return (Uri.UnescapeDataString(parts[0]), parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : String.Empty);
            }

            if (!String.IsNullOrEmpty(camera.UserName))
            {
                return (camera.UserName, camera.Password ?? String.Empty);
            }

            string userName = null;
            string password = null;
            foreach (var parameter in uri.Query.TrimStart('?').Split('&'))
            {
                var parts = parameter.Split(new[] { '=' }, 2);
                var value = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : String.Empty;
                switch (parts[0].ToUpperInvariant())
                {
                    case "USER":
                        userName = value;
                        break;
                    case "PWD":
                        password = value;
                        break;
                }
            }
            return (userName ?? String.Empty, password ?? String.Empty);
        }

        private async Task ReceiveAsync(CancellationToken cancellationToken)
        {
            var uri = new Uri(camera.Url);
            // Pushed forward by every piece of the sound: a connection that stops sending is made again.
            using (var watchdog = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            using (var commandClient = new TcpClient { NoDelay = true })
            using (var dataClient = new TcpClient { NoDelay = true })
            {
                watchdog.CancelAfter(CameraStreamReader.ConnectTimeout);
                await commandClient.ConnectAsync(uri.Host, uri.Port, watchdog.Token).ConfigureAwait(false);
                var commands = commandClient.GetStream();
                var connectionId = await StartSoundAsync(commands, watchdog.Token).ConfigureAwait(false);

                await dataClient.ConnectAsync(uri.Host, uri.Port, watchdog.Token).ConfigureAwait(false);
                var data = dataClient.GetStream();
                await SendAsync(data, DataConnection, DataLoginRequest, connectionId, watchdog.Token).ConfigureAwait(false);

                watchdog.CancelAfter(CameraStreamReader.StallTimeout);
                var tasks = new[] { ReadSoundAsync(data, watchdog), SendKeepAliveAsync(commands, watchdog.Token), SkipPacketsAsync(commands, watchdog.Token) };
                var ended = await Task.WhenAny(tasks).ConfigureAwait(false);
                var stalled = watchdog.IsCancellationRequested;
                watchdog.Cancel();
                try
                {
                    await Task.WhenAll(tasks).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is OperationCanceledException)
                {
                    // The one that ended first tells the reason.
                }

                if (stalled)
                {
                    throw new OperationCanceledException();
                }
                await ended.ConfigureAwait(false);
            }
        }

        /// <summary>Logs in and starts the sound. Returns the identifier the data connection has to show.</summary>
        private async Task<byte[]> StartSoundAsync(NetworkStream commands, CancellationToken cancellationToken)
        {
            var (userName, password) = GetCredentials(camera);
            var credentials = new byte[2 * CredentialLength];
            if (!TryWriteCredential(userName, credentials, 0) || !TryWriteCredential(password, credentials, CredentialLength))
            {
                throw new UnauthorizedAccessException($"its username or password is longer than {CredentialLength - 1} characters, the camera cannot have such one.");
            }

            var answer = await RequestAsync(commands, LoginRequest, Array.Empty<byte>(), LoginResponse, cancellationToken).ConfigureAwait(false);
            CheckResult(answer, "the camera refuses the connection");

            answer = await RequestAsync(commands, VerifyRequest, credentials, VerifyResponse, cancellationToken).ConfigureAwait(false);
            if (GetResult(answer) != 0)
            {
                throw new UnauthorizedAccessException($"the camera refuses the username or the password (code {GetResult(answer)}).");
            }

            answer = await RequestAsync(commands, SoundStartRequest, new byte[] { 1 }, SoundStartResponse, cancellationToken).ConfigureAwait(false);
            CheckResult(answer, "the camera does not give its sound");
            const int connectionIdLength = 4;
            return answer.Length >= 2 + connectionIdLength
                ? answer.AsSpan(2, connectionIdLength).ToArray()
                : throw new InvalidDataException("the camera does not tell the connection of its sound");
        }

        private async Task ReadSoundAsync(NetworkStream data, CancellationTokenSource watchdog)
        {
            var decoder = new ImaAdpcmDecoder();
            var lateness = new LatenessMeter();
            while (true)
            {
                var (code, content) = await ReadAsync(data, DataConnection, watchdog.Token).ConfigureAwait(false);
                if (code != SoundData || content.Length < SoundDataPosition)
                {
                    continue;
                }

                var length = BinaryPrimitives.ReadInt32LittleEndian(content.AsSpan(SoundDataPosition - 4));
                if (content[SoundFormatPosition] != AdpcmFormat || length < 0 || length > content.Length - SoundDataPosition)
                {
                    throw new InvalidDataException("the camera sends its sound in an unknown format");
                }

                watchdog.CancelAfter(CameraStreamReader.StallTimeout);
                if (LastSoundTime == null || failing)
                {
                    logger.LogInformation(connectedOnce ? $"The sound of camera {camera.Description} is received again." : $"The sound of camera {camera.Description} is recorded with its videos.");
                    connectedOnce = true;
                    // The next outage is logged again.
                    failing = false;
                }
                LastSoundTime = DateTime.UtcNow;
                var cameraTime = BinaryPrimitives.ReadUInt32LittleEndian(content);
                received(decoder.Decode(content.AsSpan(SoundDataPosition, length)), lateness.Measure(cameraTime));
            }
        }

        /// <summary>
        /// Tells how much later a packet arrived than the quickest ones, from the clock of the camera that is in every packet.
        /// </summary>
        private sealed class LatenessMeter
        {
            /// <summary>The quickest delay is forgotten this slowly (for every packet, 25 in a second): the two clocks do not run exactly together.</summary>
            private const double ForgetMilliseconds = 0.2;

            private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            private uint? firstTime;
            private double quickest = Double.MaxValue;

            public TimeSpan Measure(uint cameraTime)
            {
                firstTime ??= cameraTime;
                // The clock of the camera starts again from zero when it is full, the difference is right then too.
                var delay = clock.Elapsed.TotalMilliseconds - ((double)unchecked((int)(cameraTime - firstTime.Value)) * SoundTimeUnitMilliseconds);
                quickest = Math.Min(quickest + ForgetMilliseconds, delay);
                return TimeSpan.FromMilliseconds(delay - quickest);
            }
        }

        private static async Task SendKeepAliveAsync(NetworkStream commands, CancellationToken cancellationToken)
        {
            while (true)
            {
                await Task.Delay(KeepAliveInterval, cancellationToken).ConfigureAwait(false);
                await SendAsync(commands, CommandConnection, KeepAlive, Array.Empty<byte>(), cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>The camera sends other things too on the command connection (its settings, alarms): they are read, or it would stop.</summary>
        private static async Task SkipPacketsAsync(NetworkStream commands, CancellationToken cancellationToken)
        {
            while (true)
            {
                _ = await ReadAsync(commands, CommandConnection, cancellationToken).ConfigureAwait(false);
            }
        }

        private static async Task<byte[]> RequestAsync(NetworkStream commands, ushort request, byte[] content, ushort response, CancellationToken cancellationToken)
        {
            await SendAsync(commands, CommandConnection, request, content, cancellationToken).ConfigureAwait(false);
            while (true)
            {
                var (code, answer) = await ReadAsync(commands, CommandConnection, cancellationToken).ConfigureAwait(false);
                if (code == response)
                {
                    return answer.Length >= 2 ? answer : throw new InvalidDataException("the camera sent an answer without a result");
                }
            }
        }

        private static int GetResult(byte[] answer)
        {
            return BinaryPrimitives.ReadUInt16LittleEndian(answer);
        }

        private static void CheckResult(byte[] answer, string error)
        {
            if (GetResult(answer) != 0)
            {
                throw new IOException($"{error} (code {GetResult(answer)})");
            }
        }

        private static bool TryWriteCredential(string text, byte[] target, int position)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            if (bytes.Length >= CredentialLength)
            {
                return false;
            }

            bytes.CopyTo(target, position);
            return true;
        }

        private static async Task SendAsync(NetworkStream stream, string connection, ushort code, byte[] content, CancellationToken cancellationToken)
        {
            var packet = new byte[HeaderLength + content.Length];
            Encoding.ASCII.GetBytes(connection).CopyTo(packet, 0);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(CodePosition), code);
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(LengthPosition), content.Length);
            content.CopyTo(packet, HeaderLength);
            await stream.WriteAsync(packet, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<(ushort Code, byte[] Content)> ReadAsync(NetworkStream stream, string connection, CancellationToken cancellationToken)
        {
            var header = new byte[HeaderLength];
            await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
            var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(LengthPosition));
            if (Encoding.ASCII.GetString(header, 0, connection.Length) != connection || length < 0 || length > MaxPacketLength)
            {
                throw new InvalidDataException("the camera does not know this protocol, it is not a Netwave camera");
            }

            var content = new byte[length];
            await stream.ReadExactlyAsync(content, cancellationToken).ConfigureAwait(false);
            return (BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(CodePosition)), content);
        }
    }
}
