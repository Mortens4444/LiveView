#nullable disable // The phone app, which checks the nulls, uses this file too.
using System;
using System.Security.Cryptography;
using System.Text;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// Encrypts a video call between a phone and LiveView with a key made for that call, so that only those who know the camera stream password can call, listen and
    /// see. The phone app uses this file too.
    /// </summary>
    /// <remarks>
    /// The messages on the connection of the phone: CallInvite| from LiveView makes the phone ring. CallStart|offer|name of the camera from the phone calls LiveView
    /// (or answers its invitation), CallAnswer|error|salt is the answer: with an empty error the call has begun. Then CallSound|number|data goes in both directions,
    /// CallPicture|number|data only to the phone, which confirms it with CallPictureShown|: LiveView waits for that, so the pictures do not pile up on a slow network.
    /// LiveView watches the camera of the phone as at any other time. CallEnd|reason ends the call, the invitation or the ringing, from either side.
    /// </remarks>
    public sealed class CallCipher : IDisposable
    {
        /// <summary>The samples per second of the sound (16-bit little-endian, mono).</summary>
        public const int SampleRate = 16000;

        private const string Purpose = "LiveView phone call";
        private const int KeyLength = 32;

        /// <param name="secret">From the offer.</param>
        /// <param name="salt">From the side that answers: without it somebody could begin a recorded call again.</param>
        /// <exception cref="FormatException">The salt is wrong.</exception>
        public CallCipher(byte[] secret, string salt)
        {
            var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, KeyLength, Convert.FromBase64String(salt), Encoding.ASCII.GetBytes(Purpose));
            PhoneSound = new CipherChannel(key, 1);
            LiveViewSound = new CipherChannel(key, 2);
            LiveViewPicture = new CipherChannel(key, 3);
        }

        public CipherChannel PhoneSound { get; }

        public CipherChannel LiveViewSound { get; }

        public CipherChannel LiveViewPicture { get; }

        /// <summary>For the phone. It takes a while (the password is hashed), do not call it on the UI thread.</summary>
        /// <returns>The secret, encrypted with the camera stream password.</returns>
        public static string CreateOffer(string cameraStreamPassword, out byte[] secret)
        {
            secret = RandomNumberGenerator.GetBytes(KeyLength);
            return SharedSecretProtector.Protect(Convert.ToBase64String(secret), cameraStreamPassword, Purpose);
        }

        /// <summary>For LiveView. False when the phone has another camera stream password.</summary>
        public static bool TryReadOffer(string offer, string cameraStreamPassword, out byte[] secret)
        {
            secret = SharedSecretProtector.TryUnprotect(offer, cameraStreamPassword, Purpose, out var text) ? Convert.FromBase64String(text) : null;
            return secret != null;
        }

        /// <summary>For LiveView: a new one for every call.</summary>
        public static string CreateSalt()
        {
            return Convert.ToBase64String(RandomNumberGenerator.GetBytes(KeyLength));
        }

        public void Dispose()
        {
            PhoneSound.Dispose();
            LiveViewSound.Dispose();
            LiveViewPicture.Dispose();
        }
    }
}
