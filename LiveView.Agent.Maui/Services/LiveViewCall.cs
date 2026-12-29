#nullable enable // LiveView.Tests uses this file too.
using LiveView.Agent.Maui.Enums.Network;
using LiveView.Agent.Maui.Interfaces;
using LiveView.Core.Services.Net;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// A video call between the phone and LiveView, from the call (or from answering the invitation of LiveView) to its end. The messages are described
    /// at <see cref="CallCipher"/>. It can be used from every thread, the events are raised on background threads.
    /// </summary>
    public sealed class LiveViewCall : IDisposable
    {
        private readonly object sync = new();
        private readonly Func<string, bool> send;
        private readonly Func<Action<byte[]>, ICallSound> openSound;
        private readonly string password;
        private readonly string cameraName;
        private readonly Timer timer;
        private byte[]? secret;
        private CallCipher? cipher;
        private ICallSound? sound;
        private bool isStarted;
        private bool isAnswered;
        private bool isEnded;
        private volatile bool isMuted;

        /// <param name="send">Sends a message to LiveView. False when there is no connection.</param>
        /// <param name="openSound">Turns the microphone and the loudspeaker on; its parameter gets the sound of the microphone.</param>
        /// <param name="password">The camera stream password: the call is encrypted with it.</param>
        /// <param name="cameraName">The name of the camera of the phone that LiveView shows during the call.</param>
        public LiveViewCall(Func<string, bool> send, Func<Action<byte[]>, ICallSound> openSound, string password, string cameraName)
        {
            this.send = send;
            this.openSound = openSound;
            this.password = password;
            this.cameraName = cameraName;
            timer = new Timer(_ => End("LiveView does not answer. Update it if it is older than this app.", true));
        }

        /// <summary>
        /// The sound and the pictures go in both directions from now on.
        /// </summary>
        public event EventHandler? Answered;

        /// <summary>
        /// The call has ended, with the reason: empty when one of the sides has simply ended it.
        /// </summary>
        public event EventHandler<string>? Ended;

        /// <summary>
        /// A picture of LiveView, empty when it has none any more. <see cref="ConfirmPicture"/> has to be called when it is shown.
        /// </summary>
        public event EventHandler<byte[]>? PictureArrived;

        /// <summary>
        /// LiveView rings for less.
        /// </summary>
        public TimeSpan AnswerTimeout { get; set; } = TimeSpan.FromSeconds(60);

        public bool IsAnswered
        {
            get
            {
                lock (sync)
                {
                    return isAnswered && !isEnded;
                }
            }
        }

        /// <summary>
        /// LiveView gets silence instead of the microphone.
        /// </summary>
        public bool IsMuted
        {
            get => isMuted;
            set => isMuted = value;
        }

        /// <summary>
        /// Calls LiveView. When LiveView has invited the phone, it answers at once.
        /// </summary>
        public async Task StartAsync()
        {
            // Off the UI thread: the password is hashed, and sending may wait for the network.
            await Task.Run(() =>
            {
                var offer = CallCipher.CreateOffer(password, out var newSecret);
                lock (sync)
                {
                    if (isEnded || isStarted)
                    {
                        return;
                    }

                    isStarted = true;
                    secret = newSecret;
                    timer.Change(AnswerTimeout, Timeout.InfiniteTimeSpan);
                }

                if (!send($"{NetworkCommand.CallStart}|{offer}|{cameraName}"))
                {
                    End("The phone is not connected to LiveView.", false);
                }
            }).ConfigureAwait(false);
        }

        public Task HangUpAsync(string reason = "")
        {
            return Task.Run(() => End(reason, true));
        }

        /// <summary>
        /// The connection to LiveView is lost.
        /// </summary>
        public void OnDisconnected()
        {
            End("The connection to LiveView is lost.", false);
        }

        /// <summary>
        /// A message of LiveView.
        /// </summary>
        /// <param name="message">Its parts, the first one is the command.</param>
        public void Receive(string[] message)
        {
            if (!Enum.TryParse<NetworkCommand>(message[0], out var command))
            {
                return;
            }

            switch (command)
            {
                case NetworkCommand.CallAnswer when message.Length > 2:
                    OnAnswer(message[1], message[2]);
                    break;
                case NetworkCommand.CallSound when message.Length > 2:
                    OnSound(message[1], message[2]);
                    break;
                case NetworkCommand.CallPicture when message.Length > 2:
                    if (GetCipher()?.LiveViewPicture.TryDecrypt(message[1], message[2], out var picture) == true)
                    {
                        PictureArrived?.Invoke(this, picture);
                    }

                    break;
                case NetworkCommand.CallEnd:
                    var reason = message.Length > 1 ? message[1] : String.Empty;
                    End(reason.Length == 0 && !IsAnswered ? "LiveView refused the call." : reason, false);
                    break;
            }
        }

        /// <summary>
        /// LiveView may send the next picture.
        /// </summary>
        public void ConfirmPicture()
        {
            if (IsAnswered)
            {
                send($"{NetworkCommand.CallPictureShown}|");
            }
        }

        public void Dispose()
        {
            End(String.Empty, true);
        }

        private CallCipher? GetCipher()
        {
            lock (sync)
            {
                return isEnded ? null : cipher;
            }
        }

        private void OnAnswer(string error, string salt)
        {
            if (error.Length > 0)
            {
                End(error, false);
                return;
            }

            lock (sync)
            {
                if (isEnded || cipher != null || secret == null)
                {
                    return;
                }

                timer.Change(Timeout.Infinite, Timeout.Infinite);
                try
                {
                    cipher = new CallCipher(secret, salt);
                }
                catch (FormatException)
                {
                    // LiveView sends nothing like this.
                    return;
                }
            }

            ICallSound openedSound;
            try
            {
                openedSound = openSound(SendSound);
            }
            catch (Exception ex)
            {
                End($"The microphone or the loudspeaker cannot be used: {ex.Message}", true);
                return;
            }

            bool endedMeanwhile;
            lock (sync)
            {
                endedMeanwhile = isEnded;
                if (!endedMeanwhile)
                {
                    sound = openedSound;
                    isAnswered = true;
                }
            }

            if (endedMeanwhile)
            {
                openedSound.Dispose();
            }
            else
            {
                Answered?.Invoke(this, EventArgs.Empty);
            }
        }

        private void SendSound(byte[] samples)
        {
            // Silence is sent too: LiveView notices from it that the phone is still there.
            if (GetCipher()?.PhoneSound.Encrypt(isMuted ? new byte[samples.Length] : samples) is string encrypted)
            {
                // A piece that cannot be sent is lost; the connector notices a lost connection.
                send($"{NetworkCommand.CallSound}|{encrypted}");
            }
        }

        private void OnSound(string number, string data)
        {
            if (GetCipher()?.LiveViewSound.TryDecrypt(number, data, out var samples) != true)
            {
                return;
            }

            lock (sync)
            {
                sound?.Play(samples);
            }
        }

        private void End(string reason, bool tellLiveView)
        {
            ICallSound? openSoundOfCall;
            bool isTold;
            lock (sync)
            {
                if (isEnded)
                {
                    return;
                }

                isEnded = true;
                isTold = tellLiveView && isStarted;
                openSoundOfCall = sound;
                sound = null;
                cipher?.Dispose();
                timer.Dispose();
            }

            // Not under the lock: the thread of the microphone may be waiting for it.
            openSoundOfCall?.Dispose();
            Ended?.Invoke(this, reason);
            if (isTold)
            {
                send($"{NetworkCommand.CallEnd}|{reason}");
            }
        }
    }
}
