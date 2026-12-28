using LiveView.Core.Services.Net;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net.Sockets;
using System.Threading;

namespace LiveView.Services.Voice
{
    /// <summary>
    /// Plays the speech of the phones (LiveView.Agent.Maui) on this computer, see <see cref="VoiceCipher"/> for the messages. Several phones can speak at the
    /// same time, every connection has one speech.
    /// </summary>
    public sealed class VoiceReceiver
    {
        private readonly object sync = new object();
        private readonly Func<string> getCameraStreamPassword;
        private readonly Func<int, ISoundPlayer> createPlayer;
        private readonly ILogger logger;
        private readonly Dictionary<Socket, Speech> speeches = new Dictionary<Socket, Speech>();
        private readonly HashSet<string> usedTokens = new HashSet<string>(StringComparer.Ordinal);

        /// <param name="createPlayer">Opens the sound output with the given samples per second.</param>
        public VoiceReceiver(Func<string> getCameraStreamPassword, Func<int, ISoundPlayer> createPlayer, ILogger logger)
        {
            this.getCameraStreamPassword = getCameraStreamPassword ?? throw new ArgumentNullException(nameof(getCameraStreamPassword));
            this.createPlayer = createPlayer ?? throw new ArgumentNullException(nameof(createPlayer));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>A speech without sound for this long is over: its phone has left without a word.</summary>
        public TimeSpan SilenceTimeout { get; set; } = TimeSpan.FromSeconds(5);

        /// <returns>Null when the speech can begin, otherwise the reason for the phone.</returns>
        public string Start(Socket phone, string token)
        {
            Stop(phone);
            if (!VoiceCipher.TryOpen(token, getCameraStreamPassword(), out var cipher))
            {
                logger.LogWarning($"The speech of the phone {phone.RemoteEndPoint} is refused: it has a different camera stream password than LiveView.");
                return "The camera stream password is not the one in the General options of LiveView.";
            }

            lock (sync)
            {
                // Somebody who recorded the network cannot play an earlier speech again.
                if (!usedTokens.Add(token))
                {
                    cipher.Dispose();
                    logger.LogWarning($"The speech of {phone.RemoteEndPoint} is refused: it was sent earlier already.");
                    return "This speech was sent already.";
                }

                try
                {
                    var player = createPlayer(VoiceCipher.SampleRate);
                    var timer = new Timer(_ => Stop(phone), null, SilenceTimeout, Timeout.InfiniteTimeSpan);
                    speeches[phone] = new Speech(cipher, player, timer);
                }
                catch (Win32Exception ex)
                {
                    cipher.Dispose();
                    logger.LogError(ex, "The speech of a phone cannot be played, the sound output cannot be opened.");
                    return $"The computer of LiveView cannot play sound: {ex.Message}";
                }
            }

            logger.LogInformation($"The phone {phone.RemoteEndPoint} speaks.");
            return null;
        }

        /// <returns>Null when the piece is played (or it belongs to a speech that is over), otherwise the reason for the phone: the speech has ended.</returns>
        public string Play(Socket phone, string number, string data)
        {
            lock (sync)
            {
                if (!speeches.TryGetValue(phone, out var speech) || !speech.Cipher.TryDecrypt(number, data, out var sound))
                {
                    return null;
                }

                _ = speech.Timer.Change(SilenceTimeout, Timeout.InfiniteTimeSpan);
                try
                {
                    speech.Player.Play(sound);
                    return null;
                }
                catch (Win32Exception ex)
                {
                    // E.g. the last sound output of the computer was unplugged.
                    logger.LogError(ex, "The speech of a phone cannot be played any more.");
                    Stop(phone);
                    return $"The computer of LiveView cannot play sound: {ex.Message}";
                }
            }
        }

        /// <summary>The speech is over: what has arrived is still played.</summary>
        public void Stop(Socket phone)
        {
            lock (sync)
            {
                if (speeches.Remove(phone, out var speech))
                {
                    speech.Timer.Dispose();
                    speech.Cipher.Dispose();
                    speech.Player.Finish();
                }
            }
        }

        private sealed record Speech(VoiceCipher Cipher, ISoundPlayer Player, Timer Timer);
    }
}
