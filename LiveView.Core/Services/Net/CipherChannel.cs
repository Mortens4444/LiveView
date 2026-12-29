#nullable disable // The phone app, which checks the nulls, uses this file too.
using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// Encrypts the numbered pieces of one kind of data in one direction (AES-256-GCM). The same key can be used for several channels, when each of them has its own
    /// number. It can be used from several threads.
    /// </summary>
    public sealed class CipherChannel : IDisposable
    {
        private const int NonceLength = 12;
        private const int TagLength = 16;

        private readonly object sync = new object();
        private readonly AesGcm aes;
        private readonly byte channel;
        private long lastNumber;
        private bool disposed;

        public CipherChannel(byte[] key, byte channel)
        {
            aes = new AesGcm(key, TagLength);
            this.channel = channel;
        }

        /// <returns>The number of the piece and the encrypted data, as they are in a message: number|data. Null after it was disposed.</returns>
        public string Encrypt(byte[] data)
        {
            lock (sync)
            {
                if (disposed)
                {
                    return null;
                }

                lastNumber++;
                var result = new byte[TagLength + data.Length];
                aes.Encrypt(CreateNonce(lastNumber), data, result.AsSpan(TagLength), result.AsSpan(0, TagLength));
                return $"{lastNumber.ToString(CultureInfo.InvariantCulture)}|{Convert.ToBase64String(result)}";
            }
        }

        /// <returns>False when the piece was changed, it is not newer than the previous one, or the channel was disposed.</returns>
        public bool TryDecrypt(string number, string data, out byte[] result)
        {
            result = null;
            lock (sync)
            {
                if (disposed || !Int64.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= lastNumber)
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

                    var decrypted = new byte[bytes.Length - TagLength];
                    aes.Decrypt(CreateNonce(value), bytes.AsSpan(TagLength), bytes.AsSpan(0, TagLength), decrypted);
                    lastNumber = value;
                    result = decrypted;
                    return true;
                }
                catch (Exception ex) when (ex is FormatException || ex is CryptographicException)
                {
                    return false;
                }
            }
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (!disposed)
                {
                    disposed = true;
                    aes.Dispose();
                }
            }
        }

        /// <summary>A key is used for one speech or call only, so the number of the piece and the channel are enough: they are never used twice with the same key.</summary>
        private byte[] CreateNonce(long number)
        {
            var nonce = new byte[NonceLength];
            BinaryPrimitives.WriteInt64LittleEndian(nonce, number);
            nonce[sizeof(long)] = channel;
            return nonce;
        }
    }
}
