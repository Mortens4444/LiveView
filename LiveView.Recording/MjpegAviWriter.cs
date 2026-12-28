using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LiveView.Recording
{
    /// <summary>
    /// Writes the JPEG images of a camera into an AVI file as they are (Motion JPEG, no re-encoding, no extra library): any player plays it
    /// (Windows Media Player, VLC, browsers through VLC...). AVI 1.0: one video stream, a sound stream (PCM) when it is asked for, and an index (idx1).
    /// The file is written as name.avi.part and gets its name when it is finished (<see cref="Dispose"/>), so a finished file is always complete.
    /// When finishing fails (e.g. the disk is full, or a network folder is away for a moment), <see cref="Dispose"/> can be called again later.
    /// An AVI has one frame rate: it is the average of the frames written, so the length of the video is the real length of the motion.
    /// </summary>
    public sealed class MjpegAviWriter : IDisposable
    {
        public const string PartialExtension = ".part";

        private const int MainHeaderSize = 56;
        private const int StreamHeaderSize = 56;
        private const int BitmapInfoHeaderSize = 40;
        private const int SoundFormatSize = 16;
        private const int BytesPerSample = 2;
        private const string ImageChunk = "00dc";
        private const string SoundChunk = "01wb";
        private const uint HasIndex = 0x10;
        private const uint IsInterleaved = 0x100;
        private const uint KeyFrame = 0x10;

        /// <summary>Silence is written for the missing sound when a piece begins this much after the end of the previous one.</summary>
        private static readonly TimeSpan MaxSoundGap = TimeSpan.FromSeconds(0.5);

        /// <summary>The average speed of a shorter sound would not be exact enough, see <see cref="GetSoundSampleRate"/>.</summary>
        private static readonly TimeSpan MinSoundToMeasure = TimeSpan.FromSeconds(10);

        private readonly int soundSampleRate;
        private readonly string path;
        private readonly string partialPath;
        private FileStream stream;
        private BinaryWriter writer;
        private readonly List<Chunk> index = new List<Chunk>();
        private readonly long mainHeaderPosition;
        private readonly long streamHeaderPosition;
        private readonly long bitmapInfoPosition;
        private readonly long soundListPosition;
        private readonly long moviSizePosition;
        private readonly long moviStart;
        private DateTime? firstFrameTime;
        private DateTime lastFrameTime;
        private int width;
        private int height;
        private uint maxFrameSize;
        private uint maxSoundSize;
        private int frames;
        private long soundSamples;
        private DateTime lastSoundTime;
        private long framesEnd;
        private bool closed;
        private bool finished;

        /// <param name="soundSampleRate">The samples per second of the sound (16-bit, mono), see <see cref="WriteSound"/>; 0: a video without sound.</param>
        public MjpegAviWriter(string path, int soundSampleRate = 0)
        {
            this.soundSampleRate = soundSampleRate;
            this.path = path ?? throw new ArgumentNullException(nameof(path));
            partialPath = path + PartialExtension;
            stream = new FileStream(partialPath, FileMode.Create, FileAccess.ReadWrite, FileShare.Read);
            writer = new BinaryWriter(stream, Encoding.ASCII, true);

            WriteFourCC("RIFF");
            writer.Write(0u);
            WriteFourCC("AVI ");

            WriteFourCC("LIST");
            const uint soundListSize = 4 + (8 + StreamHeaderSize) + (8 + SoundFormatSize);
            writer.Write(4u + (8 + MainHeaderSize) + (8 + 4 + (8 + StreamHeaderSize) + (8 + BitmapInfoHeaderSize)) + (soundSampleRate > 0 ? 8 + soundListSize : 0));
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

            if (soundSampleRate > 0)
            {
                // A place for the headers of the sound, players skip it (JUNK) until there is sound.
                soundListPosition = stream.Position;
                WriteFourCC("JUNK");
                writer.Write(soundListSize);
                writer.Write(new byte[soundListSize]);
            }

            WriteFourCC("LIST");
            moviSizePosition = stream.Position;
            writer.Write(0u);
            moviStart = stream.Position;
            WriteFourCC("movi");
            framesEnd = stream.Position;
        }

        /// <summary>The finished file (while writing: with <see cref="PartialExtension"/>).</summary>
        public string Path => path;

        public int Frames => frames;

        public long Length => framesEnd;

        /// <summary>From the first frame to the last one.</summary>
        public TimeSpan Duration => firstFrameTime.HasValue ? lastFrameTime - firstFrameTime.Value : TimeSpan.Zero;

        /// <summary>False for an image of another size than the first one: an AVI has one picture size, the image needs a new file.</summary>
        public bool Accepts(byte[] jpeg)
        {
            return !firstFrameTime.HasValue || width == 0 || !TryGetJpegSize(jpeg, out var imageWidth, out var imageHeight) || (imageWidth == width && imageHeight == height);
        }

        public void WriteFrame(byte[] jpeg, DateTime time)
        {
            if (closed)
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

            WriteChunk(ImageChunk, jpeg, 0, jpeg.Length);
            lastFrameTime = time < firstFrameTime.Value ? firstFrameTime.Value : time;
            frames++;
            maxFrameSize = Math.Max(maxFrameSize, (uint)jpeg.Length);
        }

        /// <summary>
        /// Writes a piece of the sound (16-bit little-endian samples, mono). The sound before the first image is left out, a missing part (e.g. the connection of the
        /// microphone was lost) is filled with silence.
        /// </summary>
        /// <param name="time">When the piece ended, by the clock of the images.</param>
        public void WriteSound(byte[] samples, DateTime time)
        {
            if (closed)
            {
                throw new ObjectDisposedException(nameof(MjpegAviWriter));
            }

            if (samples == null || soundSampleRate <= 0 || !firstFrameTime.HasValue)
            {
                return;
            }

            var count = samples.Length / BytesPerSample;
            var start = time - TimeSpan.FromSeconds((double)count / soundSampleRate);
            var gap = start - (soundSamples == 0 ? firstFrameTime.Value : lastSoundTime);
            var skipped = 0;
            if (soundSamples == 0 && gap < TimeSpan.Zero)
            {
                skipped = (int)Math.Min(count, Math.Round(-gap.TotalSeconds * soundSampleRate));
            }
            else if (soundSamples == 0 || gap > MaxSoundGap)
            {
                WriteSilence((long)Math.Round(gap.TotalSeconds * soundSampleRate));
            }

            if (skipped < count)
            {
                WriteSoundChunk(samples, skipped, count - skipped);
                lastSoundTime = time;
            }
        }

        private void WriteSilence(long samples)
        {
            var second = new byte[soundSampleRate * BytesPerSample];
            while (samples > 0)
            {
                var count = (int)Math.Min(samples, soundSampleRate);
                WriteSoundChunk(second, 0, count);
                samples -= count;
            }
        }

        private void WriteSoundChunk(byte[] samples, int firstSample, int count)
        {
            var length = count * BytesPerSample;
            WriteChunk(SoundChunk, samples, firstSample * BytesPerSample, length);
            soundSamples += count;
            maxSoundSize = Math.Max(maxSoundSize, (uint)length);
        }

        private void WriteChunk(string id, byte[] data, int start, int length)
        {
            // After a failed write the incomplete chunk is overwritten.
            if (stream.Position != framesEnd)
            {
                stream.Position = framesEnd;
            }

            var offset = (uint)(framesEnd - moviStart);
            WriteFourCC(id);
            writer.Write((uint)length);
            writer.Write(data, start, length);
            if ((length & 1) == 1)
            {
                writer.Write((byte)0);
            }

            framesEnd = stream.Position;
            index.Add(new Chunk(id, offset, (uint)length));
        }

        /// <summary>
        /// Writes the index and the headers, then gives the file its name. Without frames the file is deleted.
        /// When it throws, the file is closed and stays unfinished; the next call opens it and tries it again.
        /// </summary>
        public void Dispose()
        {
            if (finished)
            {
                return;
            }

            closed = true;
            try
            {
                if (frames > 0 && stream == null)
                {
                    OpenAgain();
                }

                if (frames > 0)
                {
                    Finish();
                }
            }
            finally
            {
                CloseFile();
            }

            if (frames == 0)
            {
                File.Delete(partialPath);
            }
            else
            {
                File.Move(partialPath, path, true);
            }

            finished = true;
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

        /// <summary>Opens the unfinished file. The images and the sound that did not get into it completely are left out.</summary>
        private void OpenAgain()
        {
            stream = new FileStream(partialPath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            writer = new BinaryWriter(stream, Encoding.ASCII, true);
            while (index.Count > 0 && GetEnd(index[index.Count - 1]) > stream.Length)
            {
                var last = index[index.Count - 1];
                index.RemoveAt(index.Count - 1);
                if (last.Id == ImageChunk)
                {
                    frames--;
                }
                else
                {
                    soundSamples -= last.Length / BytesPerSample;
                }
            }

            if (index.Count > 0)
            {
                framesEnd = GetEnd(index[index.Count - 1]);
            }
        }

        /// <summary>The position after a chunk: its header is 8 bytes, its length is rounded up to an even number.</summary>
        private long GetEnd(Chunk chunk)
        {
            return moviStart + chunk.Offset + 8 + chunk.Length + (chunk.Length & 1);
        }

        private void CloseFile()
        {
            var file = stream;
            stream = null;
            writer = null;
            try
            {
                file?.Dispose();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // The end of an unfinished file could not be written, see OpenAgain. The file is closed all the same.
            }
        }

        private void Finish()
        {
            stream.Position = framesEnd;
            var moviEnd = framesEnd;
            WriteFourCC("idx1");
            writer.Write((uint)(index.Count * 16));
            foreach (var chunk in index)
            {
                WriteFourCC(chunk.Id);
                writer.Write(KeyFrame);
                writer.Write(chunk.Offset);
                writer.Write(chunk.Length);
            }

            var fileEnd = stream.Position;
            var microSecondsPerFrame = GetMicroSecondsPerFrame();
            var bufferSize = maxFrameSize + 8;
            var hasSound = soundSamples > 0;

            stream.Position = 4;
            writer.Write((uint)(fileEnd - 8));
            stream.Position = moviSizePosition;
            writer.Write((uint)(moviEnd - moviStart));

            stream.Position = mainHeaderPosition;
            writer.Write(microSecondsPerFrame);
            writer.Write((uint)Math.Min(UInt32.MaxValue, ((ulong)maxFrameSize * 1000000UL / microSecondsPerFrame) + (hasSound ? (ulong)(soundSampleRate * BytesPerSample) : 0)));
            writer.Write(0u);
            writer.Write(hasSound ? HasIndex | IsInterleaved : HasIndex);
            writer.Write((uint)frames);
            writer.Write(0u);
            writer.Write(hasSound ? 2u : 1u);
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
            writer.Write((uint)frames);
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

            if (hasSound)
            {
                WriteSoundHeaders();
            }

            stream.Position = fileEnd;
            writer.Flush();
            // Something longer may follow from a failed write.
            stream.SetLength(fileEnd);
        }

        /// <summary>
        /// The average samples per second: the clock of the microphone is not exact (a Maginon IPC sends 7800 instead of 8000), the sound would run ahead of the picture.
        /// </summary>
        private int GetSoundSampleRate()
        {
            var duration = lastSoundTime - firstFrameTime.Value;
            return duration < MinSoundToMeasure
                ? soundSampleRate
                : (int)Math.Clamp(Math.Round(soundSamples / duration.TotalSeconds), soundSampleRate * 0.9, soundSampleRate * 1.1);
        }

        private void WriteSoundHeaders()
        {
            var sampleRate = GetSoundSampleRate();
            stream.Position = soundListPosition;
            WriteFourCC("LIST");
            stream.Position += 4;
            WriteFourCC("strl");

            WriteFourCC("strh");
            writer.Write((uint)StreamHeaderSize);
            WriteFourCC("auds");
            writer.Write(0u);
            writer.Write(0u);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write(0u);
            // Samples per second = rate / scale.
            writer.Write((uint)BytesPerSample);
            writer.Write((uint)(sampleRate * BytesPerSample));
            writer.Write(0u);
            writer.Write((uint)soundSamples);
            writer.Write(maxSoundSize);
            writer.Write(UInt32.MaxValue);
            writer.Write((uint)BytesPerSample);
            writer.Write(new byte[8]);

            WriteFourCC("strf");
            writer.Write((uint)SoundFormatSize);
            const ushort pcm = 1;
            writer.Write(pcm);
            writer.Write((ushort)1);
            writer.Write((uint)sampleRate);
            writer.Write((uint)(sampleRate * BytesPerSample));
            writer.Write((ushort)BytesPerSample);
            writer.Write((ushort)(BytesPerSample * 8));
        }

        /// <summary>The average time of a frame: the frames came at the camera's own pace, the video lasts as long as the motion did.</summary>
        private uint GetMicroSecondsPerFrame()
        {
            if (frames < 2)
            {
                return 1000000;
            }

            var average = Duration.Ticks / 10.0 / (frames - 1);
            return (uint)Math.Max(10000, Math.Min(10000000, Math.Round(average)));
        }

        private void WriteFourCC(string fourCC)
        {
            writer.Write(Encoding.ASCII.GetBytes(fourCC));
        }

        /// <summary>An image or a piece of the sound in the movi list; the offset is counted from the type of the list.</summary>
        private readonly struct Chunk
        {
            public Chunk(string id, uint offset, uint length)
            {
                Id = id;
                Offset = offset;
                Length = length;
            }

            public string Id { get; }

            public uint Offset { get; }

            public uint Length { get; }
        }
    }
}
