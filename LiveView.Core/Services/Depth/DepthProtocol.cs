using System;
using System.IO;
using System.Text;

namespace LiveView.Core.Services.Depth
{
    internal static class DepthProtocol
    {
        private const int MaxLength = 64 * 1024 * 1024;

        public static BinaryWriter CreateWriter(Stream stream)
        {
            return new BinaryWriter(stream, Encoding.UTF8, true);
        }

        public static BinaryReader CreateReader(Stream stream)
        {
            return new BinaryReader(stream, Encoding.UTF8, true);
        }

        public static void WriteBytes(BinaryWriter writer, byte[] bytes)
        {
            writer.Write(bytes?.Length ?? 0);
            if (bytes != null)
            {
                writer.Write(bytes);
            }
        }

        /// <returns>Null when it is empty.</returns>
        public static byte[] ReadBytes(BinaryReader reader)
        {
            var length = reader.ReadInt32();
            if (length < 0 || length > MaxLength)
            {
                throw new InvalidDataException($"Invalid length: {length}");
            }

            if (length == 0)
            {
                return null;
            }

            var result = reader.ReadBytes(length);
            return result.Length == length ? result : throw new EndOfStreamException();
        }
    }
}
