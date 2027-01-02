using LiveView.Recording;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    [NonParallelizable]
    public class CameraStreamServerTests
    {
        private const string AccessKey = "test-access-key";
        private static readonly byte[] FrameA = { 0xFF, 0xD8, 0x01, 0x02, 0x03, 0xFF, 0xD9 };
        private static readonly byte[] FrameB = { 0xFF, 0xD8, 0x10, 0x20, 0x30, 0x40, 0xFF, 0xD9 };
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

        private X509Certificate2 certificate;
        private CameraStreamServer server;
        private RecorderEndpoint endpoint;
        private HttpClient client;

        [OneTimeSetUp]
        public void OneTimeSetUp()
        {
            certificate = CreateServerCertificate();
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            certificate.Dispose();
        }

        [SetUp]
        public void SetUp()
        {
            // Loopback only, and by its IPv4 address: "localhost" would try ::1 first.
            server = new CameraStreamServer(certificate, AccessKey, NullLogger.Instance, IPAddress.Loopback);
            server.SetCameras(new[] { 1 });
            server.Start();
            endpoint = new RecorderEndpoint { Address = "127.0.0.1", Port = server.Port, AccessKey = AccessKey, CertificateHash = server.CertificateHash };
            client = RecorderHttpClient.Create(endpoint);
            client.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
        }

        [TearDown]
        public void TearDown()
        {
            client.Dispose();
            server.Dispose();
        }

        [Test]
        public async Task TheSettingsOfACameraAreChanged()
        {
            (int Id, RecorderCameraSettings Settings)? change = null;
            string error = null;
            server.ChangeCamera = (id, settings) =>
            {
                change = (id, settings);
                return error;
            };
            Task<HttpResponseMessage> Put(string path, string json) => client.PutAsync($"{endpoint.BaseUrl}{path}", new StringContent(json, Encoding.UTF8, "application/json"));

            using (var response = await Put("camera/12/settings", "{\"Record\":true,\"Name\":\"Kapu, őrség\"}"))
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
                Assert.That((change?.Id, change?.Settings.Record, change?.Settings.Sound, change?.Settings.Name), Is.EqualTo((12, true, false, "Kapu, őrség")));
            }

            error = "Nincs mappa: őrség.";
            using (var response = await Put("camera/12/settings", "{}"))
            {
                Assert.That((response.StatusCode, await response.Content.ReadAsStringAsync()), Is.EqualTo((HttpStatusCode.Conflict, error)));
            }

            change = null;
            using (var response = await Put("camera/12/settings", "{\"Password\":\"secret\", oops}"))
            {
                Assert.That((response.StatusCode, await response.Content.ReadAsStringAsync()), Is.EqualTo((HttpStatusCode.Conflict, "The request is not valid JSON.")));
            }

            using (var response = await Put("camera/x/settings", "{}"))
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            }

            Assert.That(async () => await Put("camera/12/settings", new string(' ', 10000) + "{}"), Throws.InstanceOf<HttpRequestException>(), "too long");
            client.DefaultRequestHeaders.Authorization = null;
            using (var response = await Put("camera/12/settings", "{}"))
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            }

            Assert.That(change, Is.Null);
        }

        [Test]
        public async Task AViewerGetsTheNewestImageAtOnceThenTheNextOnes()
        {
            server.Publish(1, FrameA);
            var frames = new BlockingCollection<byte[]>();
            using (var cancellation = new CancellationTokenSource())
            using (var response = await client.GetAsync($"{endpoint.BaseUrl}camera/1", HttpCompletionOption.ResponseHeadersRead))
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(response.Content.Headers.ContentType.MediaType, Is.EqualTo("multipart/x-mixed-replace"));
                var reading = MjpegFrameReader.ReadFramesAsync(await response.Content.ReadAsStreamAsync(), frames.Add, cancellation.Token);

                Assert.That(frames.TryTake(out var first, Timeout), Is.True, "the newest image was not sent");
                Assert.That(first, Is.EqualTo(FrameA));
                Assert.That(server.GetViewerCount(1), Is.EqualTo(1));

                server.Publish(1, FrameB);
                Assert.That(frames.TryTake(out var second, Timeout), Is.True, "the new image was not sent");
                Assert.That(second, Is.EqualTo(FrameB));

                cancellation.Cancel();
                response.Dispose();
                _ = await Task.WhenAny(reading, Task.Delay(Timeout));
            }

            Assert.That(WaitFor(() => server.GetViewerCount(1) == 0), Is.True, "the viewer was not removed");
        }

        [Test]
        public async Task AReplayStartsWithTheEarlierImagesThenGoesOnWithTheNewOnes()
        {
            server.Publish(1, FrameA);
            await Task.Delay(300);
            server.Publish(1, FrameB);
            var frames = new BlockingCollection<byte[]>();
            using (var response = await client.GetAsync($"{endpoint.BaseUrl}camera/1/replay", HttpCompletionOption.ResponseHeadersRead))
            {
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                var reading = MjpegFrameReader.ReadFramesAsync(await response.Content.ReadAsStreamAsync(), frames.Add, CancellationToken.None);

                Assert.That(frames.TryTake(out var first, Timeout), Is.True, "the earlier image was not sent");
                Assert.That(first, Is.EqualTo(FrameA));
                Assert.That(frames.TryTake(out var second, Timeout), Is.True, "the newest image was not sent");
                Assert.That(second, Is.EqualTo(FrameB));
                Assert.That(frames.TryTake(out _, TimeSpan.FromMilliseconds(300)), Is.False, "an image was sent twice");

                server.Publish(1, FrameA);
                Assert.That(frames.TryTake(out var live, Timeout), Is.True, "the new image was not sent");
                Assert.That(live, Is.EqualTo(FrameA));

                server.SetCameras(new[] { 2 });
                _ = await Task.WhenAny(reading, Task.Delay(Timeout));
            }
        }

        /// <summary>The motion window should show the present soon, also when it is too slow for every image.</summary>
        [Test]
        public async Task ASlowViewerOfAReplayReachesThePresentSoon()
        {
            // 1.5 seconds of a camera with 10 big images per second. The viewer needs 100 ms for each: without leaving images out it would never catch up.
            const int imageSize = 2_000_000;
            byte[] Create(int number)
            {
                var image = new byte[imageSize];
                (image[0], image[1], image[2]) = (0xFF, 0xD8, 0xFF);
                image[3] = (byte)number;
                (image[imageSize - 2], image[imageSize - 1]) = (0xFF, 0xD9);
                return image;
            }

            for (var i = 1; i <= 15; i++)
            {
                server.Publish(1, Create(i));
                await Task.Delay(100);
            }

            var received = new ConcurrentQueue<byte>();
            using (var response = await client.GetAsync($"{endpoint.BaseUrl}camera/1/replay", HttpCompletionOption.ResponseHeadersRead))
            {
                var reading = MjpegFrameReader.ReadFramesAsync(await response.Content.ReadAsStreamAsync(), image =>
                {
                    received.Enqueue(image[3]);
                    Thread.Sleep(100);
                }, CancellationToken.None);

                Assert.That(WaitFor(() => received.Contains((byte)15)), Is.True, "the newest image was not sent");
                var numbers = received.ToArray();
                Assert.That(numbers[0], Is.LessThan(8), "it starts with an early image (not surely with the first one: only those of the last seconds are kept)");
                Assert.That(numbers, Is.Ordered);
                Assert.That(numbers, Has.Length.LessThan(12), "images are left out");

                server.SetCameras(new[] { 2 });
                _ = await Task.WhenAny(reading, Task.Delay(Timeout));
            }
        }

        [Test]
        public async Task AReplayDoesNotShowTheImagesFromBeforeALostStream()
        {
            server.Publish(1, FrameA);
            server.Reset(1);
            server.Publish(1, FrameB);
            var frames = new BlockingCollection<byte[]>();
            using (var response = await client.GetAsync($"{endpoint.BaseUrl}camera/1/replay", HttpCompletionOption.ResponseHeadersRead))
            {
                var reading = MjpegFrameReader.ReadFramesAsync(await response.Content.ReadAsStreamAsync(), frames.Add, CancellationToken.None);

                Assert.That(frames.TryTake(out var first, Timeout), Is.True);
                Assert.That(first, Is.EqualTo(FrameB));

                server.SetCameras(new[] { 2 });
                _ = await Task.WhenAny(reading, Task.Delay(Timeout));
            }
        }

        [Test]
        public async Task WithoutOrWithAWrongKeyTheAnswerIs401()
        {
            using (var withoutKey = new HttpClient(new SocketsHttpHandler { SslOptions = { RemoteCertificateValidationCallback = (sender, cert, chain, errors) => true } }))
            {
                var response = await withoutKey.GetAsync($"{endpoint.BaseUrl}camera/1", HttpCompletionOption.ResponseHeadersRead);
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
                Assert.That(response.Headers.WwwAuthenticate.ToString(), Does.StartWith("Basic"));
            }

            using (var wrongKey = RecorderHttpClient.Create(new RecorderEndpoint { Address = "127.0.0.1", Port = server.Port, AccessKey = "wrong", CertificateHash = server.CertificateHash }))
            {
                var response = await wrongKey.GetAsync($"{endpoint.BaseUrl}status");
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            }

            Assert.That(server.GetViewerCount(1), Is.Zero);
        }

        [Test]
        public async Task AnotherCertificateHashIsRejectedByTheClient()
        {
            using (var pinnedToAnother = RecorderHttpClient.Create(new RecorderEndpoint { Address = "127.0.0.1", Port = server.Port, AccessKey = AccessKey, CertificateHash = new string('A', 64) }))
            {
                await Assert.ThatAsync(() => pinnedToAnother.GetStringAsync($"{endpoint.BaseUrl}status"), Throws.InstanceOf<HttpRequestException>());
            }
        }

        [Test]
        public async Task AnUnknownCameraIs404()
        {
            var response = await client.GetAsync($"{endpoint.BaseUrl}camera/2");

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }

        [Test]
        public async Task AViewerOfARemovedCameraIsDisconnected()
        {
            server.Publish(1, FrameA);
            var frames = new BlockingCollection<byte[]>();
            using (var response = await client.GetAsync($"{endpoint.BaseUrl}camera/1", HttpCompletionOption.ResponseHeadersRead))
            {
                var reading = MjpegFrameReader.ReadFramesAsync(await response.Content.ReadAsStreamAsync(), frames.Add, CancellationToken.None);
                Assert.That(frames.TryTake(out _, Timeout), Is.True);

                server.SetCameras(new[] { 2 });

                Assert.That(await Task.WhenAny(reading, Task.Delay(Timeout)), Is.SameAs(reading), "the viewer was not disconnected");
            }
        }

        [Test]
        public async Task ViewersChangedIsRaisedWhenAViewerComesAndGoes()
        {
            var changes = new BlockingCollection<int>();
            server.ViewersChanged += (sender, cameraId) => changes.Add(server.GetViewerCount(cameraId));
            using (var response = await client.GetAsync($"{endpoint.BaseUrl}camera/1", HttpCompletionOption.ResponseHeadersRead))
            {
                Assert.That(changes.TryTake(out var whenConnected, Timeout), Is.True);
                Assert.That(whenConnected, Is.EqualTo(1));
            }

            Assert.That(changes.TryTake(out var whenDisconnected, Timeout), Is.True);
            Assert.That(whenDisconnected, Is.Zero);
        }

        [Test]
        public async Task StatusReturnsTheJsonOfTheProviderAndReloadRaisesTheEvent()
        {
            server.StatusProvider = () => "{\"MachineName\":\"TEST\"}";
            var reloaded = new ManualResetEventSlim();
            server.ReloadRequested += (sender, e) => reloaded.Set();

            Assert.That(await client.GetStringAsync($"{endpoint.BaseUrl}status"), Is.EqualTo("{\"MachineName\":\"TEST\"}"));
            var response = await client.PostAsync($"{endpoint.BaseUrl}reload", new ByteArrayContent(Array.Empty<byte>()));

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(reloaded.Wait(Timeout), Is.True);
        }

        [Test]
        public async Task AWatchedCameraIsRecordedAsSoonAsTheFolderIsSet()
        {
            using (var service = new MotionRecordingService(options => new SkiaMotionMeter(options), NullLogger.Instance, server))
            {
                service.Start(CreateSettings(null));
                Assert.That(service.Streams, Is.Empty, "nobody watches it, and it has no folder for its recordings");

                using (await client.GetAsync($"{endpoint.BaseUrl}camera/1", HttpCompletionOption.ResponseHeadersRead))
                {
                    Assert.That(WaitFor(() => service.Streams.Count == 1), Is.True);
                    Assert.That(service.Streams.Single().Recorder, Is.Null, "only shown");

                    Assert.That(service.Apply(CreateSettings(System.IO.Path.GetTempPath())), Is.EqualTo(2), "stopped and started");
                    Assert.That(service.Streams.Single().Recorder, Is.Not.Null);
                    Assert.That(service.Apply(CreateSettings(System.IO.Path.GetTempPath())), Is.Zero);
                }
            }
        }

        /// <summary>Nothing listens on port 9 of the loopback address: nothing is recorded.</summary>
        private static RecorderSettings CreateSettings(string folder)
        {
            var settings = new RecorderSettings { MotionRecording = new MotionRecordingOptions { Folder = folder } };
            settings.Cameras.Add(new RecorderCamera { Id = 1, Name = "LiveView.Recorder.Tests", Url = "http://127.0.0.1:9/camera", Record = true });
            settings.Validate();
            return settings;
        }

        [Test]
        public void TheHashIsTheUppercaseSha256OfTheCertificate()
        {
            Assert.That(server.CertificateHash, Is.EqualTo(Convert.ToHexString(SHA256.HashData(certificate.RawData))));
        }

        private static bool WaitFor(Func<bool> condition)
        {
            var until = DateTime.UtcNow + Timeout;
            while (DateTime.UtcNow < until)
            {
                if (condition())
                {
                    return true;
                }
                Thread.Sleep(20);
            }
            return condition();
        }

        /// <summary>Exported and loaded again: SChannel cannot use the ephemeral key of a certificate created in memory.</summary>
        private static X509Certificate2 CreateServerCertificate()
        {
            using (var rsa = RSA.Create(2048))
            {
                var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using (var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)))
                {
                    return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.UserKeySet);
                }
            }
        }
    }
}
