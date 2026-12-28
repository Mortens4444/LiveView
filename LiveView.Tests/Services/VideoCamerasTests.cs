using LiveView.Core.Services.Net;
using LiveView.Recording;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Network.Interfaces;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Tests.Services
{
    /// <summary>The files themselves are played by the agent, here the images are made by the test.</summary>
    [TestFixture]
    public class VideoCamerasTests
    {
        [Test]
        public async Task EveryFileIsACameraWithThePasswordOfTheScreens()
        {
            var videos = new List<TestVideo>();
            using (var cameras = new VideoCameras(new[] { @"C:\videos\gate.avi", @"C:\videos\Kis kapu.mp4" }, "secret", IPAddress.Loopback, 0, file =>
            {
                videos.Add(new TestVideo(file));
                return videos[^1];
            }, NullLogger.Instance))
            {
                cameras.Listen();

                Assert.That(cameras.Names, Is.EqualTo(new[] { "video/gate", "video/Kis_kapu" }));
                Assert.That(videos[0].File, Is.EqualTo(@"C:\videos\gate.avi"));
                Assert.That(await GetAsync(cameras, "video/gate", "secret").ConfigureAwait(false), Is.EqualTo(HttpStatusCode.OK));
                Assert.That(await GetAsync(cameras, "video/gate", "wrong").ConfigureAwait(false), Is.EqualTo(HttpStatusCode.Unauthorized));
                Assert.That(await GetAsync(cameras, "video/other", "secret").ConfigureAwait(false), Is.EqualTo(HttpStatusCode.NotFound));
            }

            Assert.That(videos, Has.All.Property(nameof(TestVideo.IsDisposed)).True);
        }

        [Test]
        public void ThereIsNoneWithoutFiles()
        {
            Assert.That(VideoCameras.Start(Array.Empty<string>(), file => new TestVideo(file), NullLogger.Instance), Is.Null);
        }

        private static async Task<HttpStatusCode> GetAsync(VideoCameras cameras, string name, string password)
        {
            var uri = new Uri($"http://127.0.0.1:{cameras.Port}/{name}");
            using (var client = CameraStreamReader.CreateHttpClient(uri, ScreenCameras.UserName, password))
            using (var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
            {
                return response.StatusCode;
            }
        }

        private sealed class TestVideo : IImageSource, IDisposable
        {
            public TestVideo(string file)
            {
                File = file;
            }

            public string File { get; }

            public bool IsDisposed { get; private set; }

            public Task<byte[]> CaptureAsync(CancellationToken token)
            {
                return Task.FromResult<byte[]>(null);
            }

            public void Dispose()
            {
                IsDisposed = true;
            }
        }
    }
}
