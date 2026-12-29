using System;
using System.IO;
using System.Text.Json;

namespace LiveView.Core.Services
{
    /// <summary>The messages between LiveView and its helper programs go as their length (32 bits) and their JSON.</summary>
    public static class MessageProtocol
    {
        private const int MaxLength = 64 * 1024 * 1024;

        public static void Write<T>(Stream stream, T message)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(message);
            stream.Write(BitConverter.GetBytes(bytes.Length), 0, sizeof(int));
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        /// <returns>Null at the end of the stream: the other side has closed it.</returns>
        public static T Read<T>(Stream stream)
            where T : class
        {
            var header = new byte[sizeof(int)];
            if (stream.ReadAtLeast(header, header.Length, false) < header.Length)
            {
                return null;
            }

            var length = BitConverter.ToInt32(header, 0);
            if (length <= 0 || length > MaxLength)
            {
                throw new InvalidDataException($"Invalid length: {length}");
            }

            var bytes = new byte[length];
            stream.ReadExactly(bytes);
            return JsonSerializer.Deserialize<T>(bytes);
        }
    }
}
