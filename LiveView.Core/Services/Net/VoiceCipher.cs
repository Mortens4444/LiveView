#nullable disable // The phone app, which checks the nulls, uses this file too.
using System;
using System.Security.Cryptography;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// Encrypts one speech from a phone to LiveView (AES-256-GCM with a key made for that speech), so that only somebody who knows the camera stream password can
    /// speak through the computer of LiveView, and nobody else on the network can listen. The phone app uses this file too.
    /// </summary>
    /// <remarks>
    /// The messages: VoiceStart|<see cref="Token"/>, then VoiceData|number|data for every piece of the sound (<see cref="Encrypt"/>), then VoiceStop|. LiveView
    /// answers with VoiceAnswer|, which has an error text when it cannot play the speech.
    /// </remarks>
    public sealed class VoiceCipher : IDisposable
    {
        /// <summary>The samples per second of the speech (16-bit little-endian, mono).</summary>
        public const int SampleRate = 16000;

        private const string Purpose = "LiveView phone voice";
        private const int KeyLength = 32;

        private readonly CipherChannel sound;

        private VoiceCipher(byte[] key, string token)
        {
            sound = new CipherChannel(key, 0);
            Token = token;
        }

        /// <summary>The key of the speech, encrypted with the camera stream password.</summary>
        public string Token { get; }

        /// <summary>For the phone: a new key. It takes a while (the password is hashed), do not call it on the UI thread.</summary>
        public static VoiceCipher Create(string cameraStreamPassword)
        {
            var key = RandomNumberGenerator.GetBytes(KeyLength);
            return new VoiceCipher(key, SharedSecretProtector.Protect(Convert.ToBase64String(key), cameraStreamPassword, Purpose));
        }

        /// <summary>For LiveView: the key of a speech that begins. False when the phone has another camera stream password.</summary>
        public static bool TryOpen(string token, string cameraStreamPassword, out VoiceCipher cipher)
        {
            cipher = SharedSecretProtector.TryUnprotect(token, cameraStreamPassword, Purpose, out var key)
                ? new VoiceCipher(Convert.FromBase64String(key), token)
                : null;
            return cipher != null;
        }

        /// <returns>The number of the piece and the encrypted sound, as they are in the message: number|data.</returns>
        public string Encrypt(byte[] sound)
        {
            return this.sound.Encrypt(sound);
        }

        /// <returns>False when the piece was changed, or it is not newer than the previous one.</returns>
        public bool TryDecrypt(string number, string data, out byte[] sound)
        {
            return this.sound.TryDecrypt(number, data, out sound);
        }

        public void Dispose()
        {
            sound.Dispose();
        }
    }
}
