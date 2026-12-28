using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recording
{
    /// <summary>
    /// Reads the sound of a computer from its LiveView agent, which serves it next to the pictures of the screens (http://address:port/sound, with the same password):
    /// a WAV file without an end, so players can open it too.
    /// </summary>
    public sealed class ScreenSoundReader : CameraSoundReader
    {
        /// <summary>The samples per second of the sound (16-bit, mono).</summary>
        public const int SampleRate = 48000;

        /// <summary>The path of the sound at the server of the agent.</summary>
        public const string Path = "sound";
        public const string ContentType = "audio/wav";

        public const int PieceMilliseconds = 40;
        public const int SamplesPerPiece = SampleRate * PieceMilliseconds / 1000;

        private const int BytesPerSample = 2;
        private const uint WithoutEnd = UInt32.MaxValue;

        private static readonly Regex ScreenPath = new Regex("^/(screen/[0-9]+|screens|program/.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly Uri address;
        private readonly string userName;
        private readonly string password;

        /// <param name="camera">Its URL is the one of a screen or of a program, see <see cref="IsScreen"/>.</param>
        public ScreenSoundReader(RecorderCamera camera, Action<byte[], TimeSpan> received, ILogger logger)
            : this(new UriBuilder((camera ?? throw new ArgumentNullException(nameof(camera))).Url) { Path = Path, Query = String.Empty, Fragment = String.Empty }.Uri,
                  camera.UserName, camera.Password, $"camera {camera.Description}", received, logger)
        {
        }

        /// <param name="address">Of the sound itself.</param>
        public ScreenSoundReader(Uri address, string userName, string password, string description, Action<byte[], TimeSpan> received, ILogger logger) : base(description, received, logger)
        {
            this.address = address ?? throw new ArgumentNullException(nameof(address));
            this.userName = userName;
            this.password = password;
        }

        /// <summary>Whether it is the URL of a screen or of a program of a LiveView agent.</summary>
        public static bool IsScreen(string url)
        {
            return CameraStreamReader.IsMjpegStream(url) && ScreenPath.IsMatch(new Uri(url).AbsolutePath);
        }

        /// <summary>The beginning of the WAV file.</summary>
        public static byte[] CreateHeader()
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(WithoutEnd);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1); // PCM
                writer.Write((short)1); // mono
                writer.Write(SampleRate);
                writer.Write(SampleRate * BytesPerSample);
                writer.Write((short)BytesPerSample);
                writer.Write((short)(BytesPerSample * 8));
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(WithoutEnd);
                return stream.ToArray();
            }
        }

        protected override async Task ReceiveAsync(CancellationToken cancellationToken)
        {
            // Pushed forward by every piece of the sound: a connection that stops sending is made again.
            using (var watchdog = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            using (var client = CameraStreamReader.CreateHttpClient(address, userName, password))
            {
                watchdog.CancelAfter(CameraStreamReader.ConnectTimeout);
                using (var response = await client.GetAsync(CameraStreamReader.RemoveUserInfo(address), HttpCompletionOption.ResponseHeadersRead, watchdog.Token).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.NotFound)
                    {
                        throw new IOException("the agent does not share the sound of its computer: it is turned off, or the agent is older");
                    }

                    if (response.StatusCode == HttpStatusCode.Unauthorized)
                    {
                        throw new IOException("the agent refuses the user name or the password");
                    }

                    _ = response.EnsureSuccessStatusCode();
                    using (var stream = await response.Content.ReadAsStreamAsync(watchdog.Token).ConfigureAwait(false))
                    {
                        var header = CreateHeader();
                        var receivedHeader = new byte[header.Length];
                        await stream.ReadExactlyAsync(receivedHeader, watchdog.Token).ConfigureAwait(false);
                        if (!receivedHeader.AsSpan().SequenceEqual(header))
                        {
                            throw new InvalidDataException("the agent sends its sound in an unknown format");
                        }

                        var lateness = new LatenessMeter();
                        for (long pieces = 0; ; pieces++)
                        {
                            watchdog.CancelAfter(CameraStreamReader.StallTimeout);
                            var samples = new byte[SamplesPerPiece * BytesPerSample];
                            await stream.ReadExactlyAsync(samples, watchdog.Token).ConfigureAwait(false);
                            OnReceived(samples, lateness.Measure(pieces * PieceMilliseconds));
                        }
                    }
                }
            }
        }
    }
}
