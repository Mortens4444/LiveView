using LiveView.Core.Services.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Network.Interfaces;
using NUnit.Framework;
using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Tests.Services
{
    /// <summary>The screen itself is not captured here: no request has the right password and a screen too.</summary>
    [TestFixture]
    public class ScreenCamerasTests
    {
        [Test]
        public void ItIsOffWithoutAPassword()
        {
            Assert.That(ScreenCameras.Start(NullLogger.Instance), Is.Null);
        }

        [Test]
        public async Task EveryScreenIsACameraAndAllOfThemTogetherToo()
        {
            using (var cameras = new ScreenCameras(new[] { 1, 5 }, "secret", IPAddress.Loopback, 0, 4, 0, NullLogger.Instance))
            {
                cameras.Listen();

                Assert.That(cameras.Names, Is.EqualTo(new[] { "screen/1", "screen/5", "screens" }));
                Assert.That(await GetAsync(cameras, "screen/1", null).ConfigureAwait(false), Is.EqualTo(HttpStatusCode.Unauthorized));
                Assert.That(await GetAsync(cameras, "screen/2", "secret").ConfigureAwait(false), Is.EqualTo(HttpStatusCode.NotFound));
            }
        }

        [TestCase("1", new[] { 1 })]
        [TestCase(" 5; ALL,1;5;", new[] { 5, 0, 1 })]
        public void TheWebcamsAreTheNumbersOfTheScreensAndAll(string setting, int[] expected)
        {
            Assert.That(ScreenWebcams.TryParse(setting, out var screens), Is.True);
            Assert.That(screens.Select(screen => screen ?? 0), Is.EqualTo(expected));
        }

        [TestCase(";")]
        [TestCase("1;second")]
        [TestCase("-1")]
        public void AWrongListOfWebcamsIsNotUsed(string setting)
        {
            Assert.That(ScreenWebcams.TryParse(setting, out _), Is.False);
        }

        [Test]
        public void ThereAreNoWebcamsWithoutTheSetting()
        {
            Assert.That(ScreenWebcams.Start(NullLogger.Instance), Is.Null);
        }

        [Test]
        public async Task TheWebcamPipeSendsTheLengthAndTheImageOnlyWhileItIsOpen()
        {
            var source = new TestSource();
            using (var pipe = new WebcamPipe(source, 50, NullLogger.Instance))
            {
                pipe.Start();
                await Task.Delay(100).ConfigureAwait(false);
                Assert.That(source.Captures, Is.Zero);

                for (var i = 0; i < 2; i++)
                {
                    using (var client = new NamedPipeClientStream(".", pipe.FullName.Substring(@"\\.\pipe\".Length), PipeDirection.In))
                    {
                        await client.ConnectAsync(5000).ConfigureAwait(false);
                        using (var reader = new BinaryReader(client))
                        {
                            Assert.That(reader.ReadInt32(), Is.EqualTo(3));
                            Assert.That(reader.ReadBytes(3), Is.EqualTo(new byte[] { 1, 2, 3 }));
                            source.Fails = true;
                            while (reader.ReadInt32() != 0)
                            {
                                _ = reader.ReadBytes(3);
                            }
                            source.Fails = false;
                        }
                    }
                }
            }
        }

        private static async Task<HttpStatusCode> GetAsync(ScreenCameras cameras, string name, string password)
        {
            using (var client = new HttpClient())
            {
                if (password != null)
                {
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ScreenCameras.UserName}:{password}")));
                }
                using (var response = await client.GetAsync($"http://127.0.0.1:{cameras.Port}/{name}", HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                {
                    return response.StatusCode;
                }
            }
        }

        private sealed class TestSource : IImageSource
        {
            private int captures;

            public int Captures => Volatile.Read(ref captures);

            public volatile bool Fails;

            public Task<byte[]> CaptureAsync(CancellationToken token)
            {
                _ = Interlocked.Increment(ref captures);
                return Fails ? throw new InvalidOperationException("The screen cannot be captured.") : Task.FromResult(new byte[] { 1, 2, 3 });
            }
        }
    }
}
