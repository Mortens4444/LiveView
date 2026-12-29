using LiveView.Core.Services.Net;
using LiveView.Core.Services.Sound;
using LiveView.Services.Voice;
using System;
using System.ComponentModel;

namespace LiveView.Services.Calls
{
    /// <summary>A microphone of this computer, and the default sound output of Windows.</summary>
    public sealed class ComputerCallSound : ICallSound
    {
        /// <summary>40 ms: a smaller piece would only be more messages.</summary>
        private const int PieceSamples = CallCipher.SampleRate / 25;

        private static readonly TimeSpan MaxDelay = TimeSpan.FromMilliseconds(400);

        private readonly WaveOutPlayer player;
        private readonly SoundCapture microphone;
        private readonly Action<byte[]> captured;
        private readonly byte[] piece = new byte[PieceSamples * sizeof(short)];
        private int length;

        /// <param name="captured">Gets the pieces of the microphone (16-bit little-endian samples, mono) on its thread.</param>
        /// <param name="microphoneFailed">Gets the reason when there is no usable microphone: then the other side can still be heard.</param>
        /// <param name="getMicrophoneId">The microphone to use, it may be changed during the call; empty: the default one of Windows.</param>
        /// <exception cref="Win32Exception">The computer has no sound output, or it cannot be used.</exception>
        public ComputerCallSound(Action<byte[]> captured, Action<string> microphoneFailed, Func<string> getMicrophoneId)
        {
            this.captured = captured;
            player = new WaveOutPlayer(CallCipher.SampleRate, MaxDelay);
            SessionDucking.TurnOff();
            microphone = new SoundCapture(true, CallCipher.SampleRate, Microphone_Received, microphoneFailed, true, getMicrophoneId);
        }

        public void Play(byte[] samples)
        {
            player.Play(samples);
        }

        public void Dispose()
        {
            microphone.Dispose();
            player.Dispose();
        }

        private void Microphone_Received(short[] samples)
        {
            var bytes = new byte[samples.Length * sizeof(short)];
            Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
            for (var start = 0; start < bytes.Length;)
            {
                var count = Math.Min(piece.Length - length, bytes.Length - start);
                Buffer.BlockCopy(bytes, start, piece, length, count);
                start += count;
                length += count;
                if (length == piece.Length)
                {
                    length = 0;
                    captured((byte[])piece.Clone());
                }
            }
        }
    }
}
