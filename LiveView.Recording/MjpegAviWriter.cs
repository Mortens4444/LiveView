using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LiveView.Recording
{
    /// <summary>
    /// Writes the JPEG images of a camera into an AVI file as they are (Motion JPEG, no re-encoding, no extra library): any player plays it
    /// (Windows Media Player, VLC, browsers through VLC...). AVI 1.0: one video stream and an index (idx1).
    /// The file is written as name.avi.part and gets its name when it is finished (<see cref="Dispose"/>), so a finished file is always complete.
    /// An AVI has one frame rate: it is the average of the frames written, so the length of the video is the real length of the motion.
    /// </summary>
    public sealed class MjpegAviWriter : IDisposable
    {
        public const string PartialExtension = ".part";

        private const int MainHeaderSize = 56;
        private const int StreamHeaderSize = 56;
        private const int BitmapInfoHeaderSize = 40;
        private const uint HasIndex = 0x10;
        private const uint KeyFrame = 0x10;

        private readonly string path;
        private readonly string partialPath;
        private readonly FileStream stream;
        private readonly BinaryWriter writer;
        private readonly List<KeyValuePair<uint, uint>> index = new List<KeyValuePair<uint, uint>>();
        private readonly long mainHeaderPosition;
        private readonly long streamHeaderPosition;
        private readonly long bitmapInfoPosition;
        private readonly long moviSizePosition;
        private readonly long moviStart;
        private DateTime? firstFrameTime;
        private DateTime lastFrameTime;
        private int width;
        private int height;
        private uint maxFrameSize;
        private bool disposed;

        public MjpegAviWriter(string path)
        {
            this.path = path ?? throw new ArgumentNullException(nameof(path));
            partialPath = path + PartialExtension;
            stream = new FileStream(partialPath, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
            writer = new BinaryWriter(stream, Encoding.ASCII, true);

            WriteFourCC("RIFF");
            writer.Write(0u);
            WriteFourCC("AVI ");

            WriteFourCC("LIST");
            writer.Write(4u + (8 + MainHeaderSize) + (8 + 4 + (8 + StreamHeaderSize) + (8 + BitmapInfoHeaderSize)));
            WriteFourCC("hdrl");

            WriteFourCC("avih");
            writer.Write((uint)MainHeaderSize);
            mainHeaderPosition = stream.Position;
            writer.Write(new byte[MainHeaderSize]);

            WriteFourCC("LIST");
            writer.Write(4u + (8 + StreamHeaderSize) + (8 + BitmapInfoHeaderSize));
            WriteFourCC("strl");

            WriteFourCC("strh");
            writer.Write((uint)StreamHeaderSize);
            streamHeaderPosition = stream.Position;
            writer.Write(new byte[StreamHeaderSize]);

            WriteFourCC("strf");
            writer.Write((uint)BitmapInfoHeaderSize);
            bitmapInfoPosition = stream.Position;
            writer.Write(new byte[BitmapInfoHeaderSize]);

            WriteFourCC("LIST");
            moviSizePosition = stream.Position;
            writer.Write(0u);
            moviStart = stream.Position;
            WriteFourCC("movi");
        }

        /// <summary>The finished file (while writing: with <see cref="PartialExtension"/>).</summary>
        public string Path => path;

        public int Frames => index.Count;

        public long Length => stream.Length;

        /// <summary>From the first frame to the last one.</summary>
        public TimeSpan Duration => firstFrameTime.HasValue ? lastFrameTime - firstFrameTime.Value : TimeSpan.Zero;

        public void WriteFrame(byte[] jpeg, DateTime time)
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(MjpegAviWriter));
            }

            if (jpeg == null || jpeg.Length == 0)
            {
                return;
            }

            if (!firstFrameTime.HasValue)
            {
                firstFrameTime = time;
                _ = TryGetJpegSize(jpeg, out width, out height);
            }

            lastFrameTime = time < firstFrameTime.Value ? firstFrameTime.Value : time;
            var offset = (uint)(stream.Position - moviStart);
            WriteFourCC("00dc");
            writer.Write((uint)jpeg.Length);
            writer.Write(jpeg);
            if ((jpeg.Length & 1) == 1)
            {
                writer.Write((byte)0);
            }

            index.Add(new KeyValuePair<uint, uint>(offset, (uint)jpeg.Length));
            maxFrameSize = Math.Max(maxFrameSize, (uint)jpeg.Length);
        }

        /// <summary>Writes the index and the headers, then gives the file its name. Without frames the file is deleted.</summary>
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            try
            {
                if (index.Count > 0)
                {
                    Finish();
                }
            }
            finally
            {
                writer.Dispose();
                stream.Dispose();
            }

            if (index.Count == 0)
            {
                File.Delete(partialPath);
                return;
            }

            File.Move(partialPath, path, true);
        }

        /// <summary>Width and height from the frame header (SOF) of a JPEG. False when it has none.</summary>
        public static bool TryGetJpegSize(byte[] jpeg, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (jpeg == null || jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
            {
                return false;
            }

            var position = 2;
            while (position + 4 <= jpeg.Length)
            {
                if (jpeg[position] != 0xFF)
                {
                    return false;
                }

                var marker = jpeg[position + 1];
                if (marker == 0xFF)
                {
                    position++;
                    continue;
                }

                if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
                {
                    position += 2;
                    continue;
                }

                var length = (jpeg[position + 2] << 8) | jpeg[position + 3];
                var isFrameHeader = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
                if (isFrameHeader && position + 9 <= jpeg.Length)
                {
                    height = (jpeg[position + 5] << 8) | jpeg[position + 6];
                    width = (jpeg[position + 7] << 8) | jpeg[position + 8];
                    return width > 0 && height > 0;
                }

                if (marker == 0xD9 || marker == 0xDA)
                {
                    return false;
                }

                position += 2 + length;
            }

            return false;
        }

        private void Finish()
        {
            var moviEnd = stream.Position;
            WriteFourCC("idx1");
            writer.Write((uint)(index.Count * 16));
            foreach (var entry in index)
            {
                WriteFourCC("00dc");
                writer.Write(KeyFrame);
                writer.Write(entry.Key);
                writer.Write(entry.Value);
            }

            var fileEnd = stream.Position;
            var microSecondsPerFrame = GetMicroSecondsPerFrame();
            var bufferSize = maxFrameSize + 8;

            stream.Position = 4;
            writer.Write((uint)(fileEnd - 8));
            stream.Position = moviSizePosition;
            writer.Write((uint)(moviEnd - moviStart));

            stream.Position = mainHeaderPosition;
            writer.Write(microSecondsPerFrame);
            writer.Write((uint)Math.Min(UInt32.MaxValue, (ulong)maxFrameSize * 1000000UL / microSecondsPerFrame));
            writer.Write(0u);
            writer.Write(HasIndex);
            writer.Write((uint)index.Count);
            writer.Write(0u);
            writer.Write(1u);
            writer.Write(bufferSize);
            writer.Write((uint)width);
            writer.Write((uint)height);

            stream.Position = streamHeaderPosition;
            WriteFourCC("vids");
            WriteFourCC("MJPG");
            writer.Write(0u);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write(0u);
            // Frames per second = rate / scale.
            writer.Write(microSecondsPerFrame);
            writer.Write(1000000u);
            writer.Write(0u);
            writer.Write((uint)index.Count);
            writer.Write(bufferSize);
            writer.Write(UInt32.MaxValue);
            writer.Write(0u);
            writer.Write((short)0);
            writer.Write((short)0);
            writer.Write((short)width);
            writer.Write((short)height);

            stream.Position = bitmapInfoPosition;
            writer.Write((uint)BitmapInfoHeaderSize);
            writer.Write(width);
            writer.Write(height);
            writer.Write((ushort)1);
            writer.Write((ushort)24);
            WriteFourCC("MJPG");
            writer.Write((uint)(width * height * 3));
            writer.Write(0);
            writer.Write(0);
            writer.Write(0u);
            writer.Write(0u);

            stream.Position = fileEnd;
            writer.Flush();
        }

        /// <summary>The average time of a frame: the frames came at the camera's own pace, the video lasts as long as the motion did.</summary>
        private uint GetMicroSecondsPerFrame()
        {
            if (index.Count < 2)
            {
                return 1000000;
            }

            var average = Duration.Ticks / 10.0 / (index.Count - 1);
            return (uint)Math.Max(10000, Math.Min(10000000, Math.Round(average)));
        }

        private void WriteFourCC(string fourCC)
        {
            writer.Write(Encoding.ASCII.GetBytes(fourCC));
        }
    }
}
