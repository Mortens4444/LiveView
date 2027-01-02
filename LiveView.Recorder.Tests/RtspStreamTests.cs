using LiveView.Recording;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recorder.Tests
{
    /// <summary>No camera and no ffmpeg are needed: another program sends the images.</summary>
    [TestFixture]
    public class RtspStreamTests
    {
        private const string SendImage = "$o=[Console]::OpenStandardOutput(); $o.Write([byte[]](255,216,1,2,255,217),0,6); $o.Flush(); ";

        [TestCase("rtsp://192.0.2.1/stream", true)]
        [TestCase("RTSP://192.0.2.1:8554/stream", true)]
        [TestCase("rtsps://192.0.2.1/stream", true)]
        [TestCase("http://192.0.2.1/stream", false)]
        [TestCase("rtsp", false)]
        [TestCase(null, false)]
        public void TheUrlOfAnRtspStream(string url, bool expected)
        {
            Assert.That(RtspStream.IsRtsp(url), Is.EqualTo(expected));
            Assert.That(CameraStreamReader.CanRead(url), Is.EqualTo(expected || url?.StartsWith("http", StringComparison.Ordinal) == true));
        }

        [TestCase("rtsp://192.0.2.1:8554/ch/101?a=b", "admin", "p@ss/1:2", "rtsp://admin:p%40ss%2F1%3A2@192.0.2.1:8554/ch/101?a=b")]
        [TestCase("rtsp://me:secret@192.0.2.1/stream", "admin", "pass", "rtsp://me:secret@192.0.2.1/stream")]
        [TestCase(" rtsp://192.0.2.1/stream", "", "", "rtsp://192.0.2.1/stream")]
        [TestCase("rtsp://192.0.2.1/stream", "admin", null, "rtsp://admin:@192.0.2.1/stream")]
        public void TheLoginGetsIntoTheUrl(string url, string userName, string password, string expected)
        {
            Assert.That(RtspStream.GetUrl(new RecorderCamera { Url = url, UserName = userName, Password = password }), Is.EqualTo(expected));
        }

        [Test]
        public async Task TheImagesArriveUntilItIsStopped()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var images = new ConcurrentQueue<byte[]>();
                var reading = RtspStream.ReadAsync(CreateProcess(SendImage + SendImage + "Start-Sleep 60"), images.Enqueue, cancellation.Token);
                Assert.That(() => images.Count, Is.EqualTo(2).After(20000, 50));
                Assert.That(images.First(), Is.EqualTo(new byte[] { 255, 216, 1, 2, 255, 217 }));

                var stopwatch = Stopwatch.StartNew();
                await cancellation.CancelAsync().ConfigureAwait(false);

                Assert.That(async () => await reading.ConfigureAwait(false), Throws.InstanceOf<OperationCanceledException>());
                Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)));
            }
        }

        [TestCase("[rtsp @ 01] method DESCRIBE failed: 401 Unauthorized", typeof(UnauthorizedAccessException), "the camera refuses the username or the password")]
        [TestCase("[rtsp @ 01] method DESCRIBE failed: 404 Not Found", typeof(EndOfStreamException), "the camera answers 404 Not Found")]
        [TestCase("Error opening input file rtsp://admin:secret@192.0.2.1/", typeof(EndOfStreamException), "the camera does not answer or closed the stream")]
        public void TheReasonOfAFaultHoldsNoPassword(string message, Type type, string expected)
        {
            var startInfo = CreateProcess($"[Console]::Error.WriteLine('{message}')");

            Assert.That(async () => await RtspStream.ReadAsync(startInfo, jpeg => { }, CancellationToken.None).ConfigureAwait(false), Throws.TypeOf(type).With.Message.EqualTo(expected));
        }

        /// <summary>Many cameras lock themselves after a few refused logins.</summary>
        [Test]
        public async Task ARefusedLoginIsNotTriedAgain()
        {
            var starts = 0;
            var log = new ListLogger();
            var reader = new CameraStreamReader(new RecorderCamera { Id = 1, Url = "rtsp://192.0.2.1/stream" }, log, createRtspProcess: camera =>
            {
                starts++;
                return CreateProcess("[Console]::Error.WriteLine('method DESCRIBE failed: 401 Unauthorized')");
            });

            await reader.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);

            Assert.That(starts, Is.EqualTo(1));
            Assert.That(log.Messages.Single(), Does.Contain("refuses the username or the password"));
        }

        [Test]
        public async Task ALostStreamIsReopened()
        {
            var starts = 0;
            using (var cancellation = new CancellationTokenSource())
            {
                var reader = new CameraStreamReader(new RecorderCamera { Id = 1, Url = "rtsp://192.0.2.1/stream" }, NullLogger.Instance, createRtspProcess: camera =>
                {
                    starts++;
                    return CreateProcess(SendImage);
                });
                var running = reader.RunAsync(cancellation.Token);

                Assert.That(() => starts, Is.EqualTo(2).After(25000, 50));
                Assert.That(reader.LastImageTime, Is.Not.Null);

                await cancellation.CancelAsync().ConfigureAwait(false);
                await running.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            }
        }

        private static ProcessStartInfo CreateProcess(string script)
        {
            var result = new ProcessStartInfo("powershell.exe");
            foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", script })
            {
                result.ArgumentList.Add(argument);
            }

            return result;
        }

        private sealed class ListLogger : ILogger
        {
            public ConcurrentQueue<string> Messages { get; } = new ConcurrentQueue<string>();

            public IDisposable BeginScope<TState>(TState state) => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            {
                Messages.Enqueue(formatter(state, exception));
            }
        }
    }
}
