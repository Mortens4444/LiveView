#nullable disable // The phone app, which checks the nulls, uses this file too.
using System;
using System.Buffers.Binary;
using System.Globalization;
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
        private const int NonceLength = 12;
        private const int TagLength = 16;

        private readonly AesGcm aes;
        private long lastNumber;

        private VoiceCipher(byte[] key, string token)
        {
            aes = new AesGcm(key, TagLength);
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
            lastNumber++;
            var data = new byte[TagLength + sound.Length];
            aes.Encrypt(CreateNonce(lastNumber), sound, data.AsSpan(TagLength), data.AsSpan(0, TagLength));
            return $"{lastNumber.ToString(CultureInfo.InvariantCulture)}|{Convert.ToBase64String(data)}";
        }

        /// <returns>False when the piece was changed, or it is not newer than the previous one.</returns>
        public bool TryDecrypt(string number, string data, out byte[] sound)
        {
            sound = null;
            if (!Int64.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= lastNumber)
            {
                return false;
            }

            try
            {
                var bytes = Convert.FromBase64String(data);
                if (bytes.Length < TagLength)
                {
                    return false;
                }

                var result = new byte[bytes.Length - TagLength];
                aes.Decrypt(CreateNonce(value), bytes.AsSpan(TagLength), bytes.AsSpan(0, TagLength), result);
                lastNumber = value;
                sound = result;
                return true;
            }
            catch (Exception ex) when (ex is FormatException || ex is CryptographicException)
            {
                return false;
            }
        }

        public void Dispose()
        {
            aes.Dispose();
        }

        /// <summary>A key is used for one speech only, so the number of the piece is enough: it is never used twice with the same key.</summary>
        private static byte[] CreateNonce(long number)
        {
            var nonce = new byte[NonceLength];
            BinaryPrimitives.WriteInt64LittleEndian(nonce, number);
            return nonce;
        }
    }
}
