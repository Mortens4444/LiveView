using LiveView.Core.Services;
using NUnit.Framework;
using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace CameraForms.Tests.Services
{
    [TestFixture]
    public class UriCallerTests
    {
        [Test]
        public void ACommandIsSentWithGetAndTheCredentialsOfTheUrlAsBasicAuthentication()
        {
            using (var server = new FakeHttpServer("200 OK"))
            {
                var error = UriCaller.SendCommand($"http://admin:secret@127.0.0.1:{server.Port}/decoder_control.cgi?command=31");

                Assert.That(error, Is.Null);
                Assert.That(server.Request.Result, Does.StartWith("GET /decoder_control.cgi?command=31 HTTP/1.1\r\n"));
                Assert.That(server.Request.Result, Does.Contain($"Authorization: Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes("admin:secret"))}\r\n"));
            }
        }

        [Test]
        public void ARefusedCommandGivesTheAnswerOfTheCamera()
        {
            using (var server = new FakeHttpServer("401 Unauthorized"))
            {
                var error = UriCaller.SendCommand($"http://127.0.0.1:{server.Port}/decoder_control.cgi?command=31&user=admin&pwd=secret");

                Assert.That(error, Is.EqualTo("The camera answered: 401 Unauthorized."));
            }
        }

        [Test]
        public void ACameraThatDoesNotAnswerIsReportedWithoutTheUrl()
        {
            int port;
            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                port = ((IPEndPoint)listener.LocalEndpoint).Port;
            }

            var error = UriCaller.SendCommand($"http://127.0.0.1:{port}/decoder_control.cgi?command=31&pwd=secret", 2000);

            Assert.That(error, Does.StartWith("The camera did not answer").And.Not.Contain("secret"));
        }

        [Test]
        public void ACommandThatComesWhileOneIsSentReplacesTheWaitingOne()
        {
            var sent = new System.Collections.Concurrent.ConcurrentQueue<string>();
            using (var firstStarted = new System.Threading.ManualResetEventSlim())
            using (var releaseFirst = new System.Threading.ManualResetEventSlim())
            {
                var queue = new CameraCommandQueue(url =>
                {
                    sent.Enqueue(url);
                    if (url == "move right")
                    {
                        firstStarted.Set();
                        releaseFirst.Wait(5000);
                    }
                    return null;
                });

                queue.Send("move right");
                Assert.That(firstStarted.Wait(5000), Is.True);
                queue.Send("move left");
                queue.Send("stop");
                releaseFirst.Set();
                Assert.That(queue.Current.Wait(5000), Is.True);

                Assert.That(sent, Is.EqualTo(new[] { "move right", "stop" }));
            }
        }

        [Test]
        public void ARefusedCommandIsReported()
        {
            var errors = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var queue = new CameraCommandQueue(url => url == "left" ? "The camera refuses the username or the password." : throw new InvalidOperationException("broken"));
            queue.Failed += errors.Enqueue;

            queue.Send("left");
            Assert.That(queue.Current.Wait(5000), Is.True);
            queue.Send("right");
            Assert.That(queue.Current.Wait(5000), Is.True);

            Assert.That(errors, Is.EqualTo(new[] { "The camera refuses the username or the password.", "broken" }));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("rtsp://camera/stream")]
        [TestCase("not a url")]
        public void OnlyAnHttpUrlIsACommand(string url)
        {
            Assert.That(UriCaller.SendCommand(url), Is.EqualTo("The command is not an HTTP(S) URL."));
        }

        /// <summary>Answers one request with the given status and keeps the request text.</summary>
        private sealed class FakeHttpServer : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);

            public FakeHttpServer(string status)
            {
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                Request = Task.Run(async () =>
                {
                    using (var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false))
                    using (var stream = client.GetStream())
                    {
                        var request = new StringBuilder();
                        var buffer = new byte[4096];
                        while (!request.ToString().Contains("\r\n\r\n"))
                        {
                            var read = await stream.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
                            if (read == 0)
                            {
                                break;
                            }
                            request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                        }

                        var response = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(response, 0, response.Length).ConfigureAwait(false);
                        return request.ToString();
                    }
                });
            }

            public int Port { get; }

            public Task<string> Request { get; }

            public void Dispose()
            {
                listener.Stop();
            }
        }
    }
}
