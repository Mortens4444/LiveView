using LiveView.Core.Services.MotionRecording;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CameraForms.Tests.Services.MotionRecording
{
    [TestFixture]
    public class MjpegFrameReaderTests
    {
        private static readonly byte[] FrameA = { 0xFF, 0xD8, 0x01, 0x02, 0xFF, 0x00, 0x03, 0xFF, 0xD9 };
        private static readonly byte[] FrameB = { 0xFF, 0xD8, 0x10, 0x20, 0x30, 0x40, 0x50, 0xFF, 0xD9 };
        private static readonly byte[] FrameC = { 0xFF, 0xD8, 0xFF, 0xFF, 0x7F, 0xFF, 0xD9 };

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(7)]
        [TestCase(4096)]
        public async Task EveryFrameOfAMultipartStreamIsReturnedWhateverTheReadSizeIs(int bytesPerRead)
        {
            var stream = new ChunkedStream(CreateMultipart(FrameA, FrameB, FrameC), bytesPerRead);
            var frames = new List<byte[]>();

            await MjpegFrameReader.ReadFramesAsync(stream, frames.Add, CancellationToken.None);

            Assert.That(frames, Is.EqualTo(new[] { FrameA, FrameB, FrameC }));
        }

        [Test]
        public async Task SeveralFramesArrivingInOneReadAreAllReturned()
        {
            var data = new byte[] { 0x00, 0x11 }.Concat(FrameA).Concat(FrameB).Concat(FrameC).ToArray();
            var frames = new List<byte[]>();

            await MjpegFrameReader.ReadFramesAsync(new MemoryStream(data), frames.Add, CancellationToken.None);

            Assert.That(frames, Is.EqualTo(new[] { FrameA, FrameB, FrameC }));
        }

        [Test]
        public async Task AnUnfinishedFrameAtTheEndOfTheStreamIsNotReturned()
        {
            var data = FrameA.Concat(FrameB.Take(5)).ToArray();
            var frames = new List<byte[]>();

            await MjpegFrameReader.ReadFramesAsync(new MemoryStream(data), frames.Add, CancellationToken.None);

            Assert.That(frames, Is.EqualTo(new[] { FrameA }));
        }

        [Test]
        public async Task AFrameBiggerThanTheInitialBufferIsReturned()
        {
            var body = Enumerable.Range(0, 600 * 1024).Select(i => (byte)(i % 200)).ToArray();
            var frame = new byte[] { 0xFF, 0xD8 }.Concat(body).Concat(new byte[] { 0xFF, 0xD9 }).ToArray();
            var frames = new List<byte[]>();

            await MjpegFrameReader.ReadFramesAsync(new ChunkedStream(CreateMultipart(frame, FrameA), 64 * 1024), frames.Add, CancellationToken.None);

            Assert.That(frames, Is.EqualTo(new[] { frame, FrameA }));
        }

        private static byte[] CreateMultipart(params byte[][] frames)
        {
            var result = new List<byte>();
            foreach (var frame in frames)
            {
                result.AddRange(Encoding.ASCII.GetBytes($"--ipcamera\r\nContent-Type: image/jpeg\r\nContent-Length: {frame.Length}\r\n\r\n"));
                result.AddRange(frame);
                result.AddRange(Encoding.ASCII.GetBytes("\r\n"));
            }
            return result.ToArray();
        }

        /// <summary>Returns at most the given number of bytes per read, like a network stream.</summary>
        private sealed class ChunkedStream : MemoryStream
        {
            private readonly int bytesPerRead;

            public ChunkedStream(byte[] data, int bytesPerRead) : base(data)
            {
                this.bytesPerRead = bytesPerRead;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                return base.Read(buffer, offset, Math.Min(count, bytesPerRead));
            }

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            {
                return base.ReadAsync(buffer, offset, Math.Min(count, bytesPerRead), cancellationToken);
            }

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                return base.ReadAsync(buffer.Slice(0, Math.Min(buffer.Length, bytesPerRead)), cancellationToken);
            }
        }
    }
}
