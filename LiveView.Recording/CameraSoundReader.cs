using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recording
{
    /// <summary>Reads the sound that belongs to an MJPEG stream (which has none itself) until it is stopped; a lost connection is made again.</summary>
    public abstract class CameraSoundReader
    {
        private readonly string description;
        private readonly Action<byte[], TimeSpan> received;
        private readonly ILogger logger;
        private bool failing;
        private bool connectedOnce;

        /// <param name="description">Of the camera, for the log.</param>
        /// <param name="received">
        /// Gets every piece of the sound (16-bit little-endian samples, mono, 40 ms) on a thread of the thread pool, and how late it is: the network, above all a Wi-Fi,
        /// delivers the pieces in groups.
        /// </param>
        protected CameraSoundReader(string description, Action<byte[], TimeSpan> received, ILogger logger)
        {
            this.description = description ?? throw new ArgumentNullException(nameof(description));
            this.received = received ?? throw new ArgumentNullException(nameof(received));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>The wait before a lost connection is made again.</summary>
        public TimeSpan ReconnectDelay { get; set; } = CameraStreamReader.ReconnectDelay;

        /// <summary>UTC time of the last piece of the sound, null before the first one.</summary>
        public DateTime? LastSoundTime { get; private set; }

        /// <summary>The reader for the kind of the camera: a screen of a LiveView agent, or else a Netwave camera.</summary>
        public static CameraSoundReader Create(RecorderCamera camera, Action<byte[], TimeSpan> received, ILogger logger)
        {
            if (camera == null)
            {
                throw new ArgumentNullException(nameof(camera));
            }

            return ScreenSoundReader.IsScreen(camera.Url) ? new ScreenSoundReader(camera, received, logger) : new NetwaveSoundReader(camera, received, logger);
        }

        /// <summary>The samples per second of the sound of the camera.</summary>
        public static int GetSampleRate(RecorderCamera camera)
        {
            return ScreenSoundReader.IsScreen(camera?.Url) ? ScreenSoundReader.SampleRate : NetwaveSoundReader.SampleRate;
        }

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
                    logger.LogError($"The sound of {description} is not recorded: {ex.Message} It is not tried again until the settings of the camera change: the camera would lock itself.");
                    return;
                }
                catch (Exception ex) when (ex is IOException || ex is SocketException || ex is HttpRequestException || ex is InvalidDataException || ex is OperationCanceledException)
                {
                    // Logged once per outage, not at every retry.
                    if (!failing)
                    {
                        var reason = ex is OperationCanceledException ? "the camera does not send it" : ex.Message;
                        logger.LogWarning($"The sound of {description} is lost ({reason}), it is asked again every {ReconnectDelay.TotalSeconds:0} s. The picture is recorded without it.");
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

        /// <summary>
        /// Connects and calls <see cref="OnReceived"/> for every piece until the connection is lost (then it throws).
        /// An <see cref="UnauthorizedAccessException"/> means that it must not be tried again.
        /// </summary>
        protected abstract Task ReceiveAsync(CancellationToken cancellationToken);

        protected void OnReceived(byte[] samples, TimeSpan late)
        {
            if (LastSoundTime == null || failing)
            {
                logger.LogInformation(connectedOnce ? $"The sound of {description} is received again." : $"The sound of {description} is recorded with its videos.");
                connectedOnce = true;
                // The next outage is logged again.
                failing = false;
            }
            LastSoundTime = DateTime.UtcNow;
            received(samples, late);
        }
    }
}
