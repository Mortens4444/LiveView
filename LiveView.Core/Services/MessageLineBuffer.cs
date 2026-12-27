using System;

namespace LiveView.Core.Services
{
    /// <summary>
    /// Collects the messages of one connection until their last character, the new line arrives. TCP is a stream: a longer message (or several
    /// ones sent together, e.g. the displays of an agent) may arrive in more parts, and each part is reported separately by the server.
    /// </summary>
    public class MessageLineBuffer
    {
        private const byte NewLine = (byte)'\n';
        private const int MaximumLength = 1024 * 1024;

        private readonly object bufferLock = new object();
        private byte[] rest = Array.Empty<byte>();

        /// <summary>
        /// Returns the complete lines (with the ones kept before), or an empty array if there is none yet. The unfinished last line is kept for the
        /// next call, except when it is too long to be a message: it is returned as it is then, so that the buffer cannot grow forever.
        /// </summary>
        public byte[] Append(byte[] data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            lock (bufferLock)
            {
                var all = new byte[rest.Length + data.Length];
                Buffer.BlockCopy(rest, 0, all, 0, rest.Length);
                Buffer.BlockCopy(data, 0, all, rest.Length, data.Length);

                var completeLength = Array.LastIndexOf(all, NewLine) + 1;
                if (all.Length - completeLength > MaximumLength)
                {
                    completeLength = all.Length;
                }

                var result = new byte[completeLength];
                Buffer.BlockCopy(all, 0, result, 0, completeLength);
                rest = new byte[all.Length - completeLength];
                Buffer.BlockCopy(all, completeLength, rest, 0, rest.Length);
                return result;
            }
        }
    }
}
