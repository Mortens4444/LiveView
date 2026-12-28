using Database.Models;
using LiveView.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Tests.Services
{
    /// <summary>The live pictures of the cameras on a map, with a fake camera on this computer.</summary>
    [TestFixture]
    public class CameraPictureSourceTests
    {
        private static int lastCameraId = 1000;

        [Test]
        public void TheSameCameraIsReadOnceUntilTheLastViewerCloses()
        {
            using (var fakeCamera = new FakeMjpegCamera("200 OK"))
            {
                var camera = CreateCamera(fakeCamera);
                var first = Open(camera);
                var second = Open(camera);
                WaitUntil(() => first.Latest != null);
                Assert.That((second.Latest != null, second.Message, fakeCamera.ConnectionCount), Is.EqualTo((true, (string)null, 1)));

                first.Dispose();
                first.Dispose();
                var shown = second.Latest;
                WaitUntil(() => !ReferenceEquals(second.Latest, shown));

                second.Dispose();
                WaitUntil(() => fakeCamera.OpenConnectionCount == 0);
                Assert.That(fakeCamera.ConnectionCount, Is.EqualTo(1));
            }
        }

        [Test]
        public void ALostStreamHidesTheOldPicture()
        {
            using (var fakeCamera = new FakeMjpegCamera("200 OK"))
            using (var source = Open(CreateCamera(fakeCamera)))
            {
                WaitUntil(() => source.Latest != null);

                fakeCamera.Dispose();

                WaitUntil(() => source.Latest == null);
                Assert.That(source.Message, Is.EqualTo("The camera does not send its picture."));
            }
        }

        [Test]
        public async Task ARefusedLoginIsNotTriedAgain()
        {
            using (var fakeCamera = new FakeMjpegCamera("401 Unauthorized"))
            using (var source = Open(CreateCamera(fakeCamera)))
            {
                WaitUntil(() => source.Message == "The camera refused the username or the password.");
                await Task.Delay(LiveView.Recording.CameraStreamReader.ReconnectDelay + TimeSpan.FromSeconds(1)).ConfigureAwait(false);

                Assert.That(fakeCamera.ConnectionCount, Is.EqualTo(1), "some cameras lock themselves after a few refused logins");
            }
        }

        private static CameraPictureSource Open(Camera camera) => CameraPictureSource.Open(camera, _ => null, NullLogger.Instance);

        private static Camera CreateCamera(FakeMjpegCamera fakeCamera)
        {
            return new Camera { Id = Interlocked.Increment(ref lastCameraId), CameraName = "fake", StreamUrl = $"http://127.0.0.1:{fakeCamera.Port}/video" };
        }

        private static void WaitUntil(Func<bool> condition)
        {
            var stopwatch = Stopwatch.StartNew();
            while (!condition())
            {
                Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
                Thread.Sleep(10);
            }
        }

        internal sealed class FakeMjpegCamera : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly List<TcpClient> clients = new List<TcpClient>();
            private readonly byte[] jpeg = CreateJpeg();
            private int openConnectionCount;

            public FakeMjpegCamera(string status)
            {
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                _ = Task.Run(async () =>
                {
                    while (true)
                    {
                        TcpClient client;
                        try
                        {
                            client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                        }
                        catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException)
                        {
                            return;
                        }

                        lock (clients)
                        {
                            clients.Add(client);
                        }
                        Interlocked.Increment(ref openConnectionCount);
                        _ = Task.Run(() => ServeAsync(client, status));
                    }
                });
            }

            public int Port { get; }

            public int ConnectionCount
            {
                get
                {
                    lock (clients)
                    {
                        return clients.Count;
                    }
                }
            }

            public int OpenConnectionCount => Volatile.Read(ref openConnectionCount);

            public void Dispose()
            {
                listener.Stop();
                lock (clients)
                {
                    clients.ForEach(client => client.Dispose());
                }
            }

            private async Task ServeAsync(TcpClient client, string status)
            {
                try
                {
                    using (client)
                    using (var stream = client.GetStream())
                    {
                        _ = await stream.ReadAsync(new byte[8192]).ConfigureAwait(false);
                        if (status != "200 OK")
                        {
                            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\n\r\n")).ConfigureAwait(false);
                            return;
                        }

                        await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: multipart/x-mixed-replace;boundary=x\r\n\r\n")).ConfigureAwait(false);
                        while (true)
                        {
                            await stream.WriteAsync(Encoding.ASCII.GetBytes($"--x\r\nContent-Type: image/jpeg\r\nContent-Length: {jpeg.Length}\r\n\r\n")).ConfigureAwait(false);
                            await stream.WriteAsync(jpeg).ConfigureAwait(false);
                            await Task.Delay(50).ConfigureAwait(false);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException || ex is InvalidOperationException)
                {
                    // The connection was closed.
                }
                finally
                {
                    Interlocked.Decrement(ref openConnectionCount);
                }
            }

            private static byte[] CreateJpeg()
            {
                using (var bitmap = new Bitmap(16, 16))
                using (var stream = new MemoryStream())
                {
                    bitmap.Save(stream, ImageFormat.Jpeg);
                    return stream.ToArray();
                }
            }
        }
    }
}
