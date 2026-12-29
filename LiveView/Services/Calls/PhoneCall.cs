using LiveView.Core.Services.Net;
using System;
using System.Net.Sockets;

namespace LiveView.Services.Calls
{
    /// <summary>A video call with a phone, see <see cref="PhoneCalls"/>.</summary>
    public sealed class PhoneCall
    {
        private volatile bool isMuted;
        private volatile string microphoneError;

        internal PhoneCall(Socket phone, PhoneCallState state)
        {
            Phone = phone;
            Address = phone.RemoteEndPoint?.ToString() ?? String.Empty;
            State = state;
        }

        public Socket Phone { get; }

        /// <summary>The address and the port of the phone.</summary>
        public string Address { get; }

        /// <summary>The video source that shows the picture of the phone; null until the phone has told it.</summary>
        public string CameraName { get; internal set; }

        public PhoneCallState State { get; internal set; }

        /// <summary>Why it has ended (not translated); empty when one of the sides has simply ended it.</summary>
        public string EndReason { get; internal set; } = String.Empty;

        /// <summary>The phone gets silence instead of the microphone.</summary>
        public bool IsMuted
        {
            get => isMuted;
            set => isMuted = value;
        }

        /// <summary>Why the phone cannot hear this computer, null when it can.</summary>
        public string MicrophoneError
        {
            get => microphoneError;
            internal set => microphoneError = value;
        }

        /// <summary>From the offer of the phone.</summary>
        internal byte[] Secret { get; set; }

        internal string Salt { get; set; }

        /// <summary>Null until somebody has answered.</summary>
        internal CallCipher Cipher { get; set; }

        internal ICallSound Sound { get; set; }

        /// <summary>When its state changed, or the last sound of the phone arrived (Environment.TickCount64).</summary>
        internal long LastActivity { get; set; } = Environment.TickCount64;

        /// <summary>The pictures that the phone has not confirmed yet.</summary>
        internal int PicturesOnTheWay { get; set; }

        internal long LastPictureAt { get; set; }
    }
}
