using LiveView.Recording;
using NUnit.Framework;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class MjpegAviWriterTests
    {
        private static readonly DateTime Start = new DateTime(2026, 12, 21, 10, 0, 0);

        private string folder;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), "LiveViewAviTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(folder, true);
        }

        [Test]
        public void TheFramesAreStoredAsTheyAreWithHeadersAndIndex()
        {
            var path = Path.Combine(folder, "motion.avi");
            var frames = Enumerable.Range(0, 5).Select(i => CreateJpeg((byte)(50 * i))).ToList();
            using (var writer = new MjpegAviWriter(path))
            {
                for (var i = 0; i < frames.Count; i++)
                {
                    writer.WriteFrame(frames[i], Start.AddMilliseconds(250 * i));
                }

                Assert.That(File.Exists(path), Is.False, "unfinished: only the .part file exists");
                Assert.That(File.Exists(path + MjpegAviWriter.PartialExtension), Is.True);
            }

            var avi = Avi.Read(path);
            Assert.That(avi.Riff, Is.EqualTo("AVI "));
            Assert.That(avi.TotalFrames, Is.EqualTo(5));
            Assert.That(avi.MicroSecondsPerFrame, Is.EqualTo(250000), "1 s for 4 intervals");
            Assert.That(avi.Width, Is.EqualTo(64));
            Assert.That(avi.Height, Is.EqualTo(48));
            Assert.That(avi.Handler, Is.EqualTo("MJPG"));
            Assert.That(avi.Frames, Has.Count.EqualTo(5));
            for (var i = 0; i < frames.Count; i++)
            {
                Assert.That(avi.Frames[i], Is.EqualTo(frames[i]), $"frame {i}");
            }
            Assert.That(avi.IndexedFrames, Is.EqualTo(avi.Frames), "the index points to the same data");
            Assert.That(File.Exists(path + MjpegAviWriter.PartialExtension), Is.False);
        }

        [Test]
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        [Platform("Win", Reason = "Locking a part of a file is only advisory elsewhere.")]
        public void AVideoThatCouldNotBeFinishedIsFinishedByTheNextDispose()
        {
            var path = Path.Combine(folder, "motion.avi");
            var frames = Enumerable.Range(0, 5).Select(i => CreateJpeg((byte)(50 * i))).ToList();
            var writer = new MjpegAviWriter(path);
            for (var i = 0; i < frames.Count; i++)
            {
                writer.WriteFrame(frames[i], Start.AddMilliseconds(250 * i));
            }

            using (var blocker = new FileStream(path + MjpegAviWriter.PartialExtension, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                blocker.Lock(0, Int64.MaxValue / 2);
                Assert.That(writer.Dispose, Throws.InstanceOf<IOException>());
            }
            Assert.That(File.Exists(path), Is.False);

            var written = writer.Frames;
            writer.Dispose();

            Assert.That(File.Exists(path + MjpegAviWriter.PartialExtension), Is.False);
            if (writer.Frames == 0)
            {
                Assert.That(File.Exists(path), Is.False, "nothing got into the file before the error");
                return;
            }

            var avi = Avi.Read(path);
            Assert.That(avi.TotalFrames, Is.EqualTo(writer.Frames).And.LessThanOrEqualTo(written));
            Assert.That(avi.Frames, Is.EqualTo(frames.Take(writer.Frames)));
            Assert.That(avi.IndexedFrames, Is.EqualTo(avi.Frames));
        }

        [Test]
        public void AnImageOfAnotherSizeNeedsANewFile()
        {
            using (var writer = new MjpegAviWriter(Path.Combine(folder, "size.avi")))
            {
                Assert.That(writer.Accepts(CreateJpeg(10, 32)), Is.True, "the first image decides the size");
                writer.WriteFrame(CreateJpeg(10), Start);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(writer.Accepts(CreateJpeg(20)), Is.True);
                    Assert.That(writer.Accepts(CreateJpeg(10, 32)), Is.False);
                    Assert.That(writer.Accepts(new byte[] { 1, 2, 3, 4, 5 }), Is.True, "its size is not known");
                }
            }
        }

        [Test]
        public void TheSoundIsPutToItsPlaceByItsTime()
        {
            var path = Path.Combine(folder, "sound.avi");
            using (var writer = new MjpegAviWriter(path, 1000))
            {
                writer.WriteSound(CreateSound(100, 1), Start.AddSeconds(-1));
                writer.WriteFrame(CreateJpeg(10), Start);
                // Half of it was before the first image.
                writer.WriteSound(CreateSound(100, 2), Start.AddMilliseconds(50));
                writer.WriteSound(CreateSound(100, 3), Start.AddMilliseconds(170));
                writer.WriteFrame(CreateJpeg(20), Start.AddSeconds(1));
                // 1830 ms are missing before it.
                writer.WriteSound(CreateSound(100, 4), Start.AddMilliseconds(2100));
                writer.WriteFrame(CreateJpeg(30), Start.AddSeconds(2));

                Assert.That(writer.Frames, Is.EqualTo(3));
            }

            var avi = Avi.Read(path);
            var expected = Enumerable.Repeat((short)2, 50).Concat(Enumerable.Repeat((short)3, 100)).Concat(new short[1830]).Concat(Enumerable.Repeat((short)4, 100));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(avi.Streams, Is.EqualTo(2));
                Assert.That(avi.StreamTypes, Is.EqualTo(new[] { "vids", "auds" }));
                Assert.That(avi.TotalFrames, Is.EqualTo(3));
                Assert.That(avi.Frames, Has.Count.EqualTo(3));
                Assert.That(avi.IndexedFrames, Is.EqualTo(avi.Frames));
                Assert.That(avi.SoundLength, Is.EqualTo(2080));
                Assert.That(avi.SoundSampleRate, Is.EqualTo(1000));
                Assert.That(avi.Sound, Is.EqualTo(expected));
                Assert.That(avi.IndexedSound, Is.EqualTo(avi.Sound));
            }
        }

        [Test]
        public void TheSoundOfASlowMicrophoneStaysWithThePicture()
        {
            var path = Path.Combine(folder, "slow.avi");
            using (var writer = new MjpegAviWriter(path, 1000))
            {
                // 97 samples come in 100 ms.
                for (var i = 0; i < 300; i++)
                {
                    writer.WriteFrame(CreateJpeg(10), Start.AddMilliseconds(100 * i));
                    writer.WriteSound(CreateSound(97, 1), Start.AddMilliseconds((100 * i) + 97));
                }
            }

            var avi = Avi.Read(path);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(avi.Sound, Has.Count.EqualTo(300 * 97).And.All.EqualTo((short)1), "no silence in it");
                Assert.That(avi.SoundSampleRate, Is.EqualTo(970));
            }
        }

        [Test]
        public void AVideoWhoseSoundDidNotComeHasNoSoundStream()
        {
            var path = Path.Combine(folder, "silent.avi");
            using (var writer = new MjpegAviWriter(path, 8000))
            {
                writer.WriteFrame(CreateJpeg(10), Start);
                writer.WriteFrame(CreateJpeg(20), Start.AddSeconds(1));
            }

            var avi = Avi.Read(path);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(avi.Streams, Is.EqualTo(1));
                Assert.That(avi.StreamTypes, Is.EqualTo(new[] { "vids" }));
                Assert.That(avi.IndexedFrames, Has.Count.EqualTo(2).And.EqualTo(avi.Frames));
            }
        }

        /// <summary>The file is read by the program that plays the recordings in LiveView. It is skipped where the output of LiveView is not built.</summary>
        [Test]
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        [Platform("Win", Reason = "The ffmpeg.exe of LiveView is a Windows program.")]
        public void FfmpegReadsThePictureAndTheSound()
        {
            var root = TestContext.CurrentContext.TestDirectory;
            while (root != null && !File.Exists(Path.Combine(root, "LiveView.sln")))
            {
                root = Path.GetDirectoryName(root);
            }
            var ffmpeg = root == null ? null : Path.Combine(root, "LiveView", "bin", "Release", "net11.0-windows", "ffmpeg.exe");
            Assume.That(ffmpeg != null && File.Exists(ffmpeg), "ffmpeg.exe is in the Release output of LiveView");

            var path = Path.Combine(folder, "ffmpeg.avi");
            using (var writer = new MjpegAviWriter(path, 8000))
            {
                for (var i = 0; i < 50; i++)
                {
                    var time = Start.AddMilliseconds(40 * i);
                    writer.WriteFrame(CreateJpeg((byte)i), time);
                    writer.WriteSound(CreateSound(320, (short)(i % 2 == 0 ? 1000 : -1000)), time.AddMilliseconds(40));
                }
            }

            var startInfo = new System.Diagnostics.ProcessStartInfo(ffmpeg) { RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var argument in new[] { "-hide_banner", "-i", path, "-f", "null", "-" })
            {
                startInfo.ArgumentList.Add(argument);
            }
            using (var process = System.Diagnostics.Process.Start(startInfo))
            {
                var output = process.StandardError.ReadToEnd();
                process.WaitForExit();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(process.ExitCode, Is.Zero, output);
                    Assert.That(output, Does.Contain("Video: mjpeg").And.Contain("Audio: pcm_s16le").And.Contain("8000 Hz").And.Contain("Duration: 00:00:02.0"));
                    Assert.That(output, Does.Not.Contain("rror").And.Not.Contain("nvalid"));
                }
            }
        }

        [Test]
        public void AFileWithoutFramesIsNotKept()
        {
            var path = Path.Combine(folder, "empty.avi");
            using (new MjpegAviWriter(path))
            {
            }

            Assert.That(Directory.GetFiles(folder), Is.Empty);
        }

        [Test]
        public void TheSizeComesFromTheJpegFrameHeader()
        {
            Assert.That(MjpegAviWriter.TryGetJpegSize(CreateJpeg(10), out var width, out var height), Is.True);
            Assert.That((width, height), Is.EqualTo((64, 48)));
            Assert.That(MjpegAviWriter.TryGetJpegSize(new byte[] { 1, 2, 3, 4, 5 }, out _, out _), Is.False);
        }

        private static byte[] CreateSound(int samples, short value)
        {
            return Enumerable.Repeat(value, samples).SelectMany(BitConverter.GetBytes).ToArray();
        }

        private static byte[] CreateJpeg(byte gray, int width = 64)
        {
            using (var bitmap = new SKBitmap(width, 48))
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(new SKColor(gray, gray, gray));
                canvas.Flush();
                using (var image = SKImage.FromBitmap(bitmap))
                using (var data = image.Encode(SKEncodedImageFormat.Jpeg, 80))
                {
                    return data.ToArray();
                }
            }
        }

        /// <summary>A minimal AVI reader: the main header, the stream header, the frames of the movi list and the frames the index points to.</summary>
        private sealed class Avi
        {
            public string Riff { get; private set; }

            public uint MicroSecondsPerFrame { get; private set; }

            public uint TotalFrames { get; private set; }

            public int Width { get; private set; }

            public int Height { get; private set; }

            public string Handler { get; private set; }

            public uint Streams { get; private set; }

            public List<string> StreamTypes { get; } = new List<string>();

            public uint SoundLength { get; private set; }

            public uint SoundSampleRate { get; private set; }

            public List<short> Sound { get; } = new List<short>();

            public List<short> IndexedSound { get; } = new List<short>();

            public List<byte[]> Frames { get; } = new List<byte[]>();

            public List<byte[]> IndexedFrames { get; } = new List<byte[]>();

            public static Avi Read(string path)
            {
                var data = File.ReadAllBytes(path);
                var avi = new Avi();
                Assert.That(Encoding.ASCII.GetString(data, 0, 4), Is.EqualTo("RIFF"));
                Assert.That(BitConverter.ToUInt32(data, 4), Is.EqualTo((uint)data.Length - 8), "RIFF size");
                avi.Riff = Encoding.ASCII.GetString(data, 8, 4);
                var moviStart = -1;
                Walk(data, 12, data.Length, (id, start, size) =>
                {
                    switch (id)
                    {
                        case "avih":
                            avi.MicroSecondsPerFrame = BitConverter.ToUInt32(data, start);
                            avi.TotalFrames = BitConverter.ToUInt32(data, start + 16);
                            avi.Streams = BitConverter.ToUInt32(data, start + 24);
                            avi.Width = BitConverter.ToInt32(data, start + 32);
                            avi.Height = BitConverter.ToInt32(data, start + 36);
                            break;
                        case "strh":
                            avi.StreamTypes.Add(Encoding.ASCII.GetString(data, start, 4));
                            if (avi.StreamTypes.Count == 1)
                            {
                                avi.Handler = Encoding.ASCII.GetString(data, start + 4, 4);
                            }
                            else
                            {
                                avi.SoundLength = BitConverter.ToUInt32(data, start + 32);
                                Assert.That(BitConverter.ToUInt32(data, start + 24) / BitConverter.ToUInt32(data, start + 20), Is.EqualTo(BitConverter.ToUInt32(data, start + 56 + 8 + 4)), "rate / scale is the sample rate");
                            }
                            break;
                        case "strf" when avi.StreamTypes.Count == 2:
                            avi.SoundSampleRate = BitConverter.ToUInt32(data, start + 4);
                            break;
                        case "movi":
                            moviStart = start - 4;
                            break;
                        case "00dc":
                            avi.Frames.Add(data.Skip(start).Take(size).ToArray());
                            break;
                        case "01wb":
                            avi.Sound.AddRange(ReadSound(data, start, size));
                            break;
                        case "idx1":
                            for (var entry = start; entry < start + size; entry += 16)
                            {
                                var offset = (int)BitConverter.ToUInt32(data, entry + 8);
                                var length = (int)BitConverter.ToUInt32(data, entry + 12);
                                if (Encoding.ASCII.GetString(data, entry, 4) == "01wb")
                                {
                                    avi.IndexedSound.AddRange(ReadSound(data, moviStart + offset + 8, length));
                                }
                                else
                                {
                                    avi.IndexedFrames.Add(data.Skip(moviStart + offset + 8).Take(length).ToArray());
                                }
                            }
                            break;
                    }
                });
                return avi;
            }

            private static IEnumerable<short> ReadSound(byte[] data, int start, int size)
            {
                return Enumerable.Range(0, size / 2).Select(i => BitConverter.ToInt16(data, start + (2 * i)));
            }

            /// <summary>Calls <paramref name="visit"/> for every chunk; a LIST is visited with its type as the id, then its chunks.</summary>
            private static void Walk(byte[] data, int position, int end, Action<string, int, int> visit)
            {
                while (position + 8 <= end)
                {
                    var id = Encoding.ASCII.GetString(data, position, 4);
                    var size = (int)BitConverter.ToUInt32(data, position + 4);
                    if (id == "LIST")
                    {
                        visit(Encoding.ASCII.GetString(data, position + 8, 4), position + 12, size - 4);
                        Walk(data, position + 12, position + 8 + size, visit);
                    }
                    else
                    {
                        visit(id, position + 8, size);
                    }

                    position += 8 + size + (size & 1);
                }
            }
        }
    }
}
