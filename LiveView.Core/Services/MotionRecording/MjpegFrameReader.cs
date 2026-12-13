using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Cuts the JPEG images out of an MJPEG (multipart/x-mixed-replace) stream: an image lasts from its start (FF D8) to its end (FF D9) marker,
    /// the multipart boundaries and headers between them are skipped. Every complete image of a read is returned, even when several arrived at once.
    /// A JPEG that embeds another one (EXIF thumbnail) is not supported; IP cameras do not send such frames in MJPEG streams.
    /// </summary>
    public static class MjpegFrameReader
    {
        public const int MaxFrameSize = 16 * 1024 * 1024;

        private const byte Marker = 0xFF;
        private const byte StartOfImage = 0xD8;
        private const byte EndOfImage = 0xD9;

        /// <summary>Reads until the end of the stream or the cancellation, <paramref name="frameArrived"/> gets every image.</summary>
        public static async Task ReadFramesAsync(Stream stream, Action<byte[]> frameArrived, CancellationToken cancellationToken)
        {
            if (stream == null)
            {
                throw new ArgumentNullException(nameof(stream));
            }
            if (frameArrived == null)
            {
                throw new ArgumentNullException(nameof(frameArrived));
            }

            var buffer = new byte[256 * 1024];
            var count = 0;
            var frameStart = -1;
            var scanFrom = 0;

            while (true)
            {
                if (count == buffer.Length)
                {
                    // Only an unfinished image remains in a full buffer (everything else is dropped after each read).
                    if (buffer.Length >= MaxFrameSize)
                    {
                        count = 0;
                        frameStart = -1;
                        scanFrom = 0;
                    }
                    else
                    {
                        Array.Resize(ref buffer, Math.Min(buffer.Length * 2, MaxFrameSize));
                    }
                }

                var read = await stream.ReadAsync(buffer, count, buffer.Length - count, cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return;
                }
                count += read;

                while (true)
                {
                    if (frameStart < 0)
                    {
                        frameStart = IndexOfMarker(buffer, StartOfImage, scanFrom, count);
                        if (frameStart < 0)
                        {
                            break;
                        }
                        scanFrom = frameStart + 2;
                    }

                    var frameEnd = IndexOfMarker(buffer, EndOfImage, scanFrom, count);
                    if (frameEnd < 0)
                    {
                        // The end marker can be split between two reads: its first byte is checked again.
                        scanFrom = Math.Max(frameStart + 2, count - 1);
                        break;
                    }

                    var frameLength = frameEnd + 2 - frameStart;
                    var frame = new byte[frameLength];
                    Buffer.BlockCopy(buffer, frameStart, frame, 0, frameLength);
                    frameArrived(frame);

                    scanFrom = frameEnd + 2;
                    frameStart = -1;
                }

                // Keep only the unfinished image (or the last byte, which can be the first half of a start marker).
                int keepFrom;
                if (frameStart >= 0)
                {
                    keepFrom = frameStart;
                }
                else
                {
                    keepFrom = count > 0 && buffer[count - 1] == Marker ? count - 1 : count;
                }

                if (keepFrom > 0)
                {
                    Buffer.BlockCopy(buffer, keepFrom, buffer, 0, count - keepFrom);
                    count -= keepFrom;
                    if (frameStart >= 0)
                    {
                        frameStart -= keepFrom;
                        scanFrom -= keepFrom;
                    }
                }

                if (frameStart < 0)
                {
                    scanFrom = 0;
                }
            }
        }

        private static int IndexOfMarker(byte[] buffer, byte markerType, int from, int to)
        {
            for (var i = Math.Max(from, 0); i < to - 1; i++)
            {
                if (buffer[i] == Marker && buffer[i + 1] == markerType)
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
