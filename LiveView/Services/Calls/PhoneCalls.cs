using LiveView.Core.Enums.Network;
using LiveView.Core.Services.Net;
using Microsoft.Extensions.Logging;
using System;
using System.ComponentModel;
using System.Net.Sockets;
using System.Threading;

namespace LiveView.Services.Calls
{
    /// <summary>
    /// The video calls between LiveView and the phones (LiveView.Agent.Maui), one at a time; the messages are described at <see cref="CallCipher"/>. It can be used
    /// from every thread. Sending may wait for a slow phone, therefore nothing is sent under the lock; the windows call the methods that send on another thread.
    /// </summary>
    public sealed class PhoneCalls : IDisposable
    {
        private const int CheckMilliseconds = 500;
        private const int MaxPicturesOnTheWay = 2;

        /// <summary>A confirmation that did not come for this long is lost.</summary>
        private const int PictureTimeoutMilliseconds = 3000;

        private readonly object sync = new object();
        private readonly Func<string> getCameraStreamPassword;
        private readonly Func<Socket, string, bool> send;
        private readonly Func<Action<byte[]>, Action<string>, ICallSound> openSound;
        private readonly Func<string> getRefusal;
        private readonly ILogger logger;
        private readonly Timer timer;
        private PhoneCall current;
        private volatile string microphoneId = String.Empty;

        /// <param name="send">Sends a message to a phone. False when it could not be sent.</param>
        /// <param name="openSound">Turns the microphone and the loudspeaker on. The first parameter gets the sound of the microphone, the second one the reason when it does not work.</param>
        /// <param name="getRefusal">The reason (not translated) why nobody can answer a phone now, null when somebody can.</param>
        public PhoneCalls(Func<string> getCameraStreamPassword, Func<Socket, string, bool> send, Func<Action<byte[]>, Action<string>, ICallSound> openSound, Func<string> getRefusal, ILogger logger)
        {
            this.getCameraStreamPassword = getCameraStreamPassword ?? throw new ArgumentNullException(nameof(getCameraStreamPassword));
            this.send = send ?? throw new ArgumentNullException(nameof(send));
            this.openSound = openSound ?? throw new ArgumentNullException(nameof(openSound));
            this.getRefusal = getRefusal ?? throw new ArgumentNullException(nameof(getRefusal));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            timer = new Timer(_ => CheckTime(), null, CheckMilliseconds, CheckMilliseconds);
        }

        /// <summary>Raised on any thread when a call begins or its state changes.</summary>
        public event EventHandler<PhoneCall> Changed;

        /// <summary>So long it rings.</summary>
        public TimeSpan RingingTimeout { get; set; } = TimeSpan.FromSeconds(45);

        /// <summary>The phone sends sound all the time, silence too: without it for this long the phone is lost.</summary>
        public TimeSpan SilenceTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>The microphone that the phones hear (Microphone.Id); empty: the default one of Windows. It can be changed during a call.</summary>
        public string MicrophoneId
        {
            get => microphoneId;
            set => microphoneId = value;
        }

        /// <summary>The call that goes on or rings, null when there is none.</summary>
        public PhoneCall Current
        {
            get
            {
                lock (sync)
                {
                    return current;
                }
            }
        }

        /// <summary>The phone rings.</summary>
        /// <returns>Null when there is another call.</returns>
        public PhoneCall Call(Socket phone)
        {
            ArgumentNullException.ThrowIfNull(phone);
            PhoneCall call;
            lock (sync)
            {
                if (current != null)
                {
                    return null;
                }

                current = call = new PhoneCall(phone, PhoneCallState.Calling);
            }

            logger.LogInformation($"LiveView calls the phone {call.Address}.");
            Changed?.Invoke(this, call);
            if (!send(phone, $"{NetworkCommand.CallInvite}|"))
            {
                End(call, "The phone is not connected.", false);
            }

            return call;
        }

        /// <summary>Somebody answers the phone that calls LiveView.</summary>
        public void Answer(PhoneCall call)
        {
            ArgumentNullException.ThrowIfNull(call);
            lock (sync)
            {
                if (call != current || call.State != PhoneCallState.Ringing || call.Cipher != null)
                {
                    return;
                }

                Prepare(call);
            }

            Begin(call);
        }

        /// <summary>Ends, cancels or refuses the call.</summary>
        public void HangUp(PhoneCall call)
        {
            ArgumentNullException.ThrowIfNull(call);
            End(call, String.Empty, true);
        }

        /// <summary>A message of a phone.</summary>
        /// <param name="message">Its parts, the first one is the command.</param>
        public void Receive(Socket phone, string[] message)
        {
            ArgumentNullException.ThrowIfNull(phone);
            ArgumentNullException.ThrowIfNull(message);
            if (!Enum.TryParse<NetworkCommand>(message[0], out var command))
            {
                return;
            }

            switch (command)
            {
                case NetworkCommand.CallStart when message.Length > 2:
                    OnCallStart(phone, message[1], message[2]);
                    break;
                case NetworkCommand.CallSound when message.Length > 2:
                    OnSound(phone, message[1], message[2]);
                    break;
                case NetworkCommand.CallPictureShown:
                    lock (sync)
                    {
                        if (current?.Phone == phone && current.PicturesOnTheWay > 0)
                        {
                            current.PicturesOnTheWay--;
                        }
                    }

                    break;
                case NetworkCommand.CallEnd:
                    if (Current is PhoneCall call && call.Phone == phone)
                    {
                        End(call, message.Length > 1 ? message[1] : String.Empty, false);
                    }

                    break;
                default:
                    break;
            }
        }

        /// <summary>False while the phone has not shown the previous pictures: a new one would only be late.</summary>
        public bool CanSendPicture(PhoneCall call)
        {
            lock (sync)
            {
                return call != null && call == current && call.State == PhoneCallState.Talking
                    && (call.PicturesOnTheWay < MaxPicturesOnTheWay || Environment.TickCount64 - call.LastPictureAt > PictureTimeoutMilliseconds);
            }
        }

        /// <summary>Sends a picture (JPEG, PNG or WebP) of this side. It may wait for the network.</summary>
        public void SendPicture(PhoneCall call, byte[] picture)
        {
            CipherChannel channel;
            lock (sync)
            {
                if (!CanSendPicture(call))
                {
                    return;
                }

                // More than the limit: the confirmations were lost, they are not waited for any more.
                call.PicturesOnTheWay = call.PicturesOnTheWay < MaxPicturesOnTheWay ? call.PicturesOnTheWay + 1 : 1;
                call.LastPictureAt = Environment.TickCount64;
                channel = call.Cipher.LiveViewPicture;
            }

            if (channel.Encrypt(picture) is string encrypted)
            {
                _ = send(call.Phone, $"{NetworkCommand.CallPicture}|{encrypted}");
            }
        }

        public void Dispose()
        {
            timer.Dispose();
            if (Current is PhoneCall call)
            {
                End(call, "LiveView was closed.", true);
            }
        }

        private void OnCallStart(Socket phone, string offer, string cameraName)
        {
            // The password is hashed, it takes a while.
            if (!CallCipher.TryReadOffer(offer, getCameraStreamPassword(), out var secret))
            {
                logger.LogWarning($"The call of the phone {phone.RemoteEndPoint} is refused: it has a different camera stream password than LiveView.");
                Refuse(phone, "The camera stream password is not the one in the General options of LiveView.");
                if (Current is PhoneCall invitation && invitation.Phone == phone && invitation.State == PhoneCallState.Calling)
                {
                    End(invitation, "The phone has a different camera stream password than LiveView.", false);
                }

                return;
            }

            PhoneCall call;
            bool isInvited;
            string refusal = null;
            lock (sync)
            {
                isInvited = current?.Phone == phone && current.State == PhoneCallState.Calling && current.Cipher == null;
                if (isInvited)
                {
                    call = current;
                    call.Secret = secret;
                    call.CameraName = cameraName;
                    Prepare(call);
                }
                else
                {
                    refusal = current != null ? "LiveView is in another call." : getRefusal();
                    call = refusal != null ? null : current = new PhoneCall(phone, PhoneCallState.Ringing) { Secret = secret, CameraName = cameraName };
                }
            }

            if (refusal != null)
            {
                logger.LogInformation($"The call of the phone {phone.RemoteEndPoint} is refused: {refusal}");
                Refuse(phone, refusal);
            }
            else if (isInvited)
            {
                Begin(call);
            }
            else
            {
                logger.LogInformation($"The phone {call.Address} calls LiveView.");
                Changed?.Invoke(this, call);
            }
        }

        private void Refuse(Socket phone, string reason)
        {
            _ = send(phone, $"{NetworkCommand.CallAnswer}|{reason}|");
        }

        /// <summary>From now on it cannot be answered again. The lock must be held.</summary>
        private static void Prepare(PhoneCall call)
        {
            call.Salt = CallCipher.CreateSalt();
            call.Cipher = new CallCipher(call.Secret, call.Salt);
        }

        private void Begin(PhoneCall call)
        {
            ICallSound sound;
            try
            {
                sound = openSound(samples => SendSound(call, samples), error => OnMicrophoneFailed(call, error));
            }
            catch (Win32Exception ex)
            {
                logger.LogError(ex, "The phone call cannot begin, the sound output cannot be opened.");
                var reason = $"The computer of LiveView cannot play sound: {ex.Message}";
                Refuse(call.Phone, reason);
                End(call, reason, false);
                return;
            }

            // The answer goes before the sound: the phone needs the salt first.
            var isSent = send(call.Phone, $"{NetworkCommand.CallAnswer}||{call.Salt}");
            bool isEnded;
            lock (sync)
            {
                isEnded = call.State == PhoneCallState.Ended;
                if (!isEnded)
                {
                    call.Sound = sound;
                    call.LastActivity = Environment.TickCount64;
                    call.State = PhoneCallState.Talking;
                }
            }

            if (isEnded)
            {
                // It was ended while the sound was being opened.
                sound.Dispose();
                return;
            }

            if (!isSent)
            {
                End(call, "The connection to the phone is lost.", false);
                return;
            }

            logger.LogInformation($"The call with the phone {call.Address} has begun.");
            Changed?.Invoke(this, call);
        }

        private void SendSound(PhoneCall call, byte[] samples)
        {
            CipherChannel channel;
            lock (sync)
            {
                if (call.State != PhoneCallState.Talking)
                {
                    return;
                }

                call.MicrophoneError = null;
                channel = call.Cipher.LiveViewSound;
            }

            if (channel.Encrypt(call.IsMuted ? new byte[samples.Length] : samples) is string encrypted)
            {
                // A piece that cannot be sent is lost; a lost phone is noticed because its sound stops.
                _ = send(call.Phone, $"{NetworkCommand.CallSound}|{encrypted}");
            }
        }

        private void OnMicrophoneFailed(PhoneCall call, string error)
        {
            call.MicrophoneError = error;
            logger.LogWarning($"The phone {call.Address} cannot hear this computer, the microphone does not work: {error}");
        }

        private void OnSound(Socket phone, string number, string data)
        {
            PhoneCall call;
            lock (sync)
            {
                call = current;
                if (call?.Phone != phone || call.State != PhoneCallState.Talking || !call.Cipher.PhoneSound.TryDecrypt(number, data, out var samples))
                {
                    return;
                }

                call.LastActivity = Environment.TickCount64;
                try
                {
                    call.Sound.Play(samples);
                    return;
                }
                catch (Win32Exception ex)
                {
                    // E.g. the last sound output of the computer was unplugged.
                    logger.LogError(ex, "The sound of the phone cannot be played any more.");
                }
            }

            End(call, "The computer of LiveView cannot play sound.", true);
        }

        private void CheckTime()
        {
            PhoneCall call;
            string reason;
            lock (sync)
            {
                call = current;
                if (call == null)
                {
                    return;
                }

                var limit = call.State == PhoneCallState.Talking ? SilenceTimeout : RingingTimeout;
                if (Environment.TickCount64 - call.LastActivity < limit.TotalMilliseconds)
                {
                    return;
                }

                reason = call.State == PhoneCallState.Talking ? "The connection to the phone is lost." : "Nobody answered.";
            }

            End(call, reason, true);
        }

        private void End(PhoneCall call, string reason, bool tellPhone)
        {
            ICallSound sound;
            lock (sync)
            {
                if (call.State == PhoneCallState.Ended)
                {
                    return;
                }

                call.State = PhoneCallState.Ended;
                call.EndReason = reason;
                sound = call.Sound;
                call.Sound = null;
                call.Cipher?.Dispose();
                if (call == current)
                {
                    current = null;
                }
            }

            sound?.Dispose();
            logger.LogInformation(reason.Length == 0 ? $"The call with the phone {call.Address} has ended." : $"The call with the phone {call.Address} has ended: {reason}");
            Changed?.Invoke(this, call);
            if (tellPhone)
            {
                _ = send(call.Phone, $"{NetworkCommand.CallEnd}|{reason}");
            }
        }
    }
}
