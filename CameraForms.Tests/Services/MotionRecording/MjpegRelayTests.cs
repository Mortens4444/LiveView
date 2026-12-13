using Database.Models;
using LiveView.Core.Services.MotionRecording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace CameraForms.Tests.Services.MotionRecording
{
    [TestFixture]
    [NonParallelizable]
    public class MjpegRelayTests
    {
        private const string CameraUrl = "http://192.0.2.1/videostream.cgi";
        private static readonly byte[] FrameA = { 0xFF, 0xD8, 0x01, 0x02, 0x03, 0xFF, 0xD9 };
        private static readonly byte[] FrameB = { 0xFF, 0xD8, 0x10, 0x20, 0x30, 0x40, 0xFF, 0xD9 };
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

        private MjpegRelay relay;
        private HttpClient httpClient;

        [SetUp]
        public void SetUp()
        {
            relay = new MjpegRelay(new[] { 1 }, NullLogger.Instance);
            relay.Start();
            httpClient = new HttpClient { Timeout = Timeout };
        }

        [TearDown]
        public void TearDown()
        {
            httpClient.Dispose();
            relay.Dispose();
        }

        [Test]
        public async Task AViewerGetsTheNewestImageAtOnceThenTheNextOnes()
        {
            relay.Publish(1, FrameA);
            var frames = new BlockingCollection<byte[]>();
            using (var cancellation = new CancellationTokenSource())
            using (var response = await httpClient.GetAsync($"{relay.BaseUrl}camera/1", HttpCompletionOption.ResponseHeadersRead))
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(response.Content.Headers.ContentType.MediaType, Is.EqualTo("multipart/x-mixed-replace"));
                var stream = await response.Content.ReadAsStreamAsync();
                var reading = MjpegFrameReader.ReadFramesAsync(stream, frames.Add, cancellation.Token);

                Assert.That(frames.TryTake(out var first, Timeout), Is.True, "the newest image was not sent");
                Assert.That(first, Is.EqualTo(FrameA));

                relay.Publish(1, FrameB);
                Assert.That(frames.TryTake(out var second, Timeout), Is.True, "the new image was not sent");
                Assert.That(second, Is.EqualTo(FrameB));

                cancellation.Cancel();
                response.Dispose();
                _ = await Task.WhenAny(reading, Task.Delay(Timeout));
            }
        }

        [Test]
        public async Task AfterResetANewViewerDoesNotGetTheOutdatedImage()
        {
            relay.Publish(1, FrameA);
            relay.Reset(1);
            var frames = new BlockingCollection<byte[]>();
            using (var cancellation = new CancellationTokenSource())
            using (var response = await httpClient.GetAsync($"{relay.BaseUrl}camera/1", HttpCompletionOption.ResponseHeadersRead))
            {
                var stream = await response.Content.ReadAsStreamAsync();
                var reading = MjpegFrameReader.ReadFramesAsync(stream, frames.Add, cancellation.Token);

                Assert.That(frames.TryTake(out _, TimeSpan.FromMilliseconds(300)), Is.False, "the outdated image was sent");
                relay.Publish(1, FrameB);
                Assert.That(frames.TryTake(out var frame, Timeout), Is.True);
                Assert.That(frame, Is.EqualTo(FrameB));

                cancellation.Cancel();
                response.Dispose();
                _ = await Task.WhenAny(reading, Task.Delay(Timeout));
            }
        }

        [TestCase("camera/2")]
        [TestCase("camera/x")]
        [TestCase("other")]
        public async Task UnknownCamerasAreNotFound(string path)
        {
            using (var response = await httpClient.GetAsync($"{relay.BaseUrl}{path}"))
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            }
        }

        [Test]
        public async Task WithoutTheTokenNothingIsServed()
        {
            var withoutToken = new Uri(new Uri(relay.BaseUrl), "/camera/1");
            using (var response = await httpClient.GetAsync(withoutToken))
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            }
        }

        [Test]
        public async Task SetCameras_ChangesTheRelayedCameras()
        {
            relay.SetCameras(new[] { 2, 3 });

            Assert.That(Environment.GetEnvironmentVariable(MjpegRelay.CamerasEnvironmentVariable), Is.EqualTo("2,3"));
            Assert.That(MjpegRelay.GetStreamUrl(new Camera { Id = 1, StreamUrl = CameraUrl }, CameraUrl), Is.EqualTo(CameraUrl), "camera 1 is no longer relayed");
            Assert.That(MjpegRelay.GetStreamUrl(new Camera { Id = 3, StreamUrl = CameraUrl }, CameraUrl), Is.EqualTo($"{relay.BaseUrl}camera/3"));
            using (var response = await httpClient.GetAsync($"{relay.BaseUrl}camera/1"))
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            }
        }

        [Test]
        public void GetStreamUrl_ReplacesTheStreamUrlOfARelayedCamera()
        {
            var camera = new Camera { Id = 1, StreamUrl = CameraUrl };

            Assert.That(MjpegRelay.GetStreamUrl(camera, CameraUrl), Is.EqualTo($"{relay.BaseUrl}camera/1"));
        }

        [Test]
        public void GetStreamUrl_KeepsOtherCamerasAndOtherSources()
        {
            Assert.That(MjpegRelay.GetStreamUrl(new Camera { Id = 2, StreamUrl = CameraUrl }, CameraUrl), Is.EqualTo(CameraUrl), "not relayed camera");
            Assert.That(MjpegRelay.GetStreamUrl(new Camera { Id = 1, StreamUrl = CameraUrl }, "192.0.2.5:4444"), Is.EqualTo("192.0.2.5:4444"), "not the stream of the camera");
            Assert.That(MjpegRelay.GetStreamUrl(null, CameraUrl), Is.EqualTo(CameraUrl), "no camera");
        }

        [Test]
        public void GetStreamUrl_WithoutRelayKeepsTheUrl()
        {
            relay.Dispose();

            Assert.That(Environment.GetEnvironmentVariable(MjpegRelay.UrlEnvironmentVariable), Is.Null);
            Assert.That(MjpegRelay.GetStreamUrl(new Camera { Id = 1, StreamUrl = CameraUrl }, CameraUrl), Is.EqualTo(CameraUrl));
        }
    }
}
