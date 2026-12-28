#nullable disable // The phone app, which checks the nulls, uses this file too.
using System;
using System.Security.Cryptography;
using System.Text;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// Encrypts a short secret (e.g. the VNC password of an agent) for the plain-text connection between an agent and
    /// LiveView, with a key derived from the camera stream password that both of them know (AES-256-GCM, PBKDF2-SHA256).
    /// Only somebody who knows the camera stream password can read it, and any change of the token is detected.
    /// </summary>
    public static class SharedSecretProtector
    {
        private const int SaltLength = 16;
        private const int NonceLength = 12;
        private const int TagLength = 16;
        private const int KeyLength = 32;
        private const int Iterations = 100 * 1000;

        /// <summary>
        /// The purpose of the VNC password an agent sends to LiveView when it registers.
        /// </summary>
        public const string VncPasswordPurpose = "LiveView agent VNC password";

        /// <param name="purpose">What the secret is for; a token made for one purpose is not accepted for another.</param>
        /// <returns>Base64 without its '=' padding: no '|', ';' or '=', so it fits into the messages between the agents and LiveView.</returns>
        public static string Protect(string secret, string sharedPassword, string purpose)
        {
            if (secret == null)
            {
                throw new ArgumentNullException(nameof(secret));
            }

            var salt = RandomNumberGenerator.GetBytes(SaltLength);
            var nonce = RandomNumberGenerator.GetBytes(NonceLength);
            var plaintext = Encoding.UTF8.GetBytes(secret);
            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[TagLength];
            using (var aes = new AesGcm(DeriveKey(sharedPassword, salt), TagLength))
            {
                aes.Encrypt(nonce, plaintext, ciphertext, tag, Encoding.UTF8.GetBytes(purpose));
            }

            var token = new byte[SaltLength + NonceLength + TagLength + ciphertext.Length];
            Buffer.BlockCopy(salt, 0, token, 0, SaltLength);
            Buffer.BlockCopy(nonce, 0, token, SaltLength, NonceLength);
            Buffer.BlockCopy(tag, 0, token, SaltLength + NonceLength, TagLength);
            Buffer.BlockCopy(ciphertext, 0, token, SaltLength + NonceLength + TagLength, ciphertext.Length);
            return Convert.ToBase64String(token).TrimEnd('=');
        }

        /// <returns>False if the token is invalid, was made for another purpose, or with another shared password.</returns>
        public static bool TryUnprotect(string token, string sharedPassword, string purpose, out string secret)
        {
            secret = null;
            if (String.IsNullOrEmpty(token) || String.IsNullOrEmpty(sharedPassword))
            {
                return false;
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(token.PadRight(token.Length + (4 - token.Length % 4) % 4, '='));
            }
            catch (FormatException)
            {
                return false;
            }
            if (bytes.Length < SaltLength + NonceLength + TagLength)
            {
                return false;
            }

            var salt = bytes.AsSpan(0, SaltLength).ToArray();
            var nonce = bytes.AsSpan(SaltLength, NonceLength);
            var tag = bytes.AsSpan(SaltLength + NonceLength, TagLength);
            var ciphertext = bytes.AsSpan(SaltLength + NonceLength + TagLength);
            var plaintext = new byte[ciphertext.Length];
            try
            {
                using (var aes = new AesGcm(DeriveKey(sharedPassword, salt), TagLength))
                {
                    aes.Decrypt(nonce, ciphertext, tag, plaintext, Encoding.UTF8.GetBytes(purpose));
                }
            }
            catch (CryptographicException)
            {
                return false;
            }

            secret = Encoding.UTF8.GetString(plaintext);
            return true;
        }

        private static byte[] DeriveKey(string sharedPassword, byte[] salt)
        {
            return Rfc2898DeriveBytes.Pbkdf2(sharedPassword, salt, Iterations, HashAlgorithmName.SHA256, KeyLength);
        }
    }
}
