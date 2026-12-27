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
                            avi.Width = BitConverter.ToInt32(data, start + 32);
                            avi.Height = BitConverter.ToInt32(data, start + 36);
                            break;
                        case "strh":
                            avi.Handler = Encoding.ASCII.GetString(data, start + 4, 4);
                            break;
                        case "movi":
                            moviStart = start - 4;
                            break;
                        case "00dc":
                            avi.Frames.Add(data.Skip(start).Take(size).ToArray());
                            break;
                        case "idx1":
                            for (var entry = start; entry < start + size; entry += 16)
                            {
                                var offset = (int)BitConverter.ToUInt32(data, entry + 8);
                                var length = (int)BitConverter.ToUInt32(data, entry + 12);
                                avi.IndexedFrames.Add(data.Skip(moviStart + offset + 8).Take(length).ToArray());
                            }
                            break;
                    }
                });
                return avi;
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
