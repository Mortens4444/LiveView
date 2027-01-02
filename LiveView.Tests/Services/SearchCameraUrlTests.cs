using Database.Enums;
using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Core.Enums;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Services;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace LiveView.Tests.Services
{
    /// <summary>The search of the stream URL and of the commands of a camera, with fake cameras on this computer.</summary>
    [TestFixture]
    public class SearchCameraUrlTests
    {
        private const string Password = "se&cret";
        private const int TimeoutMs = 3000;

        [Test]
        public void TheVideoOfASlowNetwaveCameraIsFoundWithTheUrlsOfMaginon()
        {
            using (var camera = new FakeCamera(AnswerAsNetwave))
            {
                var urls = new SearchCameraUrlService().GetCameraUrls("Maginon");

                var result = SearchCameraUrlService.Find(CreateNetCamera(camera, Password), urls, -1, TimeoutMs);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(result.Answer, Is.EqualTo(CameraUrlAnswer.Mjpeg));
                    Assert.That(urls[result.Index], Does.Contain("/videostream.cgi?").And.Contains("user=[USERNAME]&pwd=[PASSWORD]"));
                    Assert.That(camera.Requests, Is.All.StartsWith("GET "), "the camera closes the connection when it gets HEAD");
                }
            }
        }

        [TestCase("Maginon")]
        [TestCase(null)]
        public void AWrongPasswordIsNotAWrongUrlAndDoesNotLockTheCamera(string manufacturer)
        {
            var service = new SearchCameraUrlService();
            var urls = manufacturer == null ? service.GetAllCameraUrls().Where(url => url.Contains("/videostream.") || url.Contains("/snapshot.")).ToList() : service.GetCameraUrls(manufacturer);
            using (var camera = new FakeCamera(AnswerAsNetwave))
            {
                var result = SearchCameraUrlService.Find(CreateNetCamera(camera, "wrong"), urls, -1, TimeoutMs);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(result, Is.EqualTo((-1, CameraUrlAnswer.Unauthorized)));
                    Assert.That(camera.Requests.Count(request => request.Contains("=wrong") || request.Contains("Authorization:")), Is.LessThanOrEqualTo(6));
                }
            }
        }

        [Test]
        public void AStillPictureIsTheResultOnlyWhenThereIsNoVideo()
        {
            var urls = new[] { "http://[IP_ADDRESS]/index.html", "http://[IP_ADDRESS]/picture.jpg", "http://[IP_ADDRESS]/other.jpg" };
            using (var camera = new FakeCamera(request => request.Contains(".jpg") ? Answer("200 OK", "image/jpeg") : Answer("200 OK", "text/html")))
            {
                Assert.That(SearchCameraUrlService.Find(CreateNetCamera(camera, Password), urls, 0, TimeoutMs), Is.EqualTo((1, CameraUrlAnswer.Image)));
            }
        }

        [Test]
        public void TheSearchStartsWithTheSelectedUrlAndTriesTheOthersToo()
        {
            var urls = new[] { "http://[IP_ADDRESS]/video", "http://[IP_ADDRESS]/1", "http://[IP_ADDRESS]/2" };
            using (var camera = new FakeCamera(request => request.StartsWith("GET /video ") ? Answer("200 OK", "multipart/x-mixed-replace;boundary=x") : Answer("404 Not Found", "text/html")))
            {
                var tried = new List<int>();

                var result = SearchCameraUrlService.Find(CreateNetCamera(camera, Password), urls, 1, TimeoutMs, (count, index) => tried.Add(index));

                Assert.That(result.Index, Is.Zero);
                Assert.That(tried, Is.EqualTo(new[] { 1, 2, 0 }));
            }
        }

        [Test]
        public void ACameraThatIsNotThereIsNotAskedWithEveryUrl()
        {
            int port;
            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                port = ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            var urls = Enumerable.Range(0, 1000).Select(index => $"http://[IP_ADDRESS]/{index}").ToList();
            var stopwatch = Stopwatch.StartNew();

            var result = SearchCameraUrlService.Find(new NetCamera { IpAddress = $"127.0.0.1:{port}" }, urls, 0, 500);

            Assert.That(result, Is.EqualTo((-1, CameraUrlAnswer.NoAnswer)));
            Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(10)));
        }

        [Test]
        public void ACameraWithDigestAuthenticationIsFound()
        {
            const string challenge = "WWW-Authenticate: Digest realm=\"camera\", nonce=\"abc\", qop=\"auth\"\r\n";
            using (var camera = new FakeCamera(request => request.Contains("Authorization: Digest ")
                ? Answer("200 OK", "multipart/x-mixed-replace;boundary=x")
                : Answer("401 Unauthorized", "text/html", challenge)))
            {
                Assert.That(UriCaller.Probe($"http://admin:secret@127.0.0.1:{camera.Port}/video", TimeoutMs), Is.EqualTo(CameraUrlAnswer.Mjpeg));
            }
        }

        [TestCase("se&cret", CameraUrlAnswer.Stream)]
        [TestCase("wrong", CameraUrlAnswer.Unauthorized)]
        public void AnRtspCameraIsAskedWithItsPassword(string password, CameraUrlAnswer expected)
        {
            using (var camera = new FakeCamera(AnswerAsRtspCamera))
            {
                var url = SearchCameraUrlService.ModifyUrl(CreateNetCamera(camera, password), "rtsp://[USERNAME]:[PASSWORD]@[IP_ADDRESS]/live/ch[CHANNEL]");

                Assert.That(UriCaller.Probe(url, TimeoutMs), Is.EqualTo(expected));
                Assert.That(camera.Requests, Is.All.Not.Contains(password), "the password is sent only as a hash");
            }
        }

        [Test]
        public void TheUrlOfTheCameraPropertiesHasPlaceholdersInsteadOfTheLoginData()
        {
            var camera = new NetCamera { IpAddress = "10.0.0.5", Username = "me", Password = "a@b&c", Channel = 2 };
            const string url = "rtsp://[USERNAME]:[PASSWORD]@[IP_ADDRESS]/ch[CHANNEL]";
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SearchCameraUrlService.GetStreamUrl(camera, url), Is.EqualTo("rtsp://{username}:{password}@{ip_address}/ch2"));
                Assert.That(SearchCameraUrlService.ModifyUrl(camera, url), Is.EqualTo("rtsp://me:a%40b%26c@10.0.0.5/ch2"));
                Assert.That(SearchCameraUrlService.GetStreamUrl(new NetCamera { IpAddress = "10.0.0.5" }, url), Is.EqualTo("rtsp://{ip_address}/ch0"));
            }
        }

        [Test]
        public void TheCommandsOfANetwaveCameraAreFoundByItsAnswer()
        {
            using (var fakeCamera = new FakeCamera(AnswerAsNetwave))
            {
                var commandSet = CameraCommandSet.Find(CreateCamera($"127.0.0.1:{fakeCamera.Port}", null));

                Assert.That(commandSet?.Name, Is.EqualTo("Netwave"));
                Assert.That(fakeCamera.Requests, Has.None.Contains("decoder_control").And.None.Contains("camera_control"), "asking must not move the camera");
            }
        }

        [TestCase("http://{ip_address}/videostream.cgi?user={username}&pwd={password}", "Netwave")]
        [TestCase("http://{ip_address}/cgi-bin/CGIStream.cgi?cmd=GetMJStream&usr={username}&pwd={password}", "Foscam HD")]
        [TestCase("http://{ip_address}/tmpfs/auto.jpg", "Hi3510")]
        [TestCase("rtsp://{ip_address}/something", null)]
        public void TheCommandsOfACameraThatCannotBeAskedAreFoundByItsUrl(string streamUrl, string expected)
        {
            Assert.That(CameraCommandSet.Find(CreateCamera(null, streamUrl))?.Name, Is.EqualTo(expected));
        }

        [Test]
        public void TheCommandListsAreUsable()
        {
            var forbidden = new[] { "reboot", "restore", "factory", "format", "delete" };
            var commandSets = CameraCommandSet.GetAll();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(commandSets.Select(commandSet => commandSet.Name), Is.EquivalentTo(new[] { "Netwave", "Foscam HD", "Hi3510", "ONVIF" }));
                foreach (var commandSet in commandSets)
                {
                    var functions = commandSet.Commands.Select(command => command.Key).ToList();
                    Assert.That(functions, Is.Unique, commandSet.Name);
                    Assert.That(functions, Is.SupersetOf(new[] { CameraFunctionType.PTZ_Stop, CameraFunctionType.PTZ_Up, CameraFunctionType.PTZ_Down, CameraFunctionType.PTZ_Left, CameraFunctionType.PTZ_Right, CameraFunctionType.PTZ_Go_To_Home, CameraFunctionType.PTZ_Load_Preset_1 }), commandSet.Name);
                    foreach (var url in commandSet.Commands.Select(command => command.Value))
                    {
                        Assert.That(Uri.TryCreate(url.Replace("{ip_address}", "10.0.0.5"), UriKind.Absolute, out _), Is.True, url);
                        Assert.That(forbidden.Any(word => url.Contains(word, StringComparison.OrdinalIgnoreCase)), Is.False, url);
                    }
                }
            }
        }

        private static NetCamera CreateNetCamera(FakeCamera camera, string password)
        {
            return new NetCamera { IpAddress = $"127.0.0.1:{camera.Port}", Username = "admin", Password = password, Width = 320, Height = 640 };
        }

        private static Camera CreateCamera(string ipAddress, string streamUrl)
        {
            return new Camera { IpAddress = ipAddress, StreamUrl = streamUrl, EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt("admin"), EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt(Password) };
        }

        private static string Answer(string status, string contentType, string header = null)
        {
            return $"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\n{header}Connection: close\r\n\r\n";
        }

        /// <summary>As the camera of the bug report (Maginon IPC, "ReeCam IP Camera"): it needs time to answer, and closes the connection of a HEAD request.</summary>
        private static string AnswerAsNetwave(string request)
        {
            Task.Delay(100).Wait();
            if (!request.StartsWith("GET "))
            {
                return null;
            }

            var target = request.Split(' ')[1];
            var path = target.Split('?')[0];
            var known = new Dictionary<string, string>
            {
                ["/videostream.cgi"] = "multipart/x-mixed-replace;boundary=ipcamera",
                ["/videostream.asf"] = "video/x-ms-asf",
                ["/snapshot.cgi"] = "image/jpeg"
            };
            if (path == "/get_status.cgi")
            {
                return Answer("200 OK", "text/plain") + "var id='000000000000';\nvar sys_ver='0.41.2.51';\n";
            }

            if (!known.TryGetValue(path, out var contentType))
            {
                return Answer("404 Not Found", "text/html");
            }

            var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"admin:{Password}"));
            return (target.Contains("user=admin") && target.Contains($"pwd={Uri.EscapeDataString(Password)}")) || request.Contains($"Authorization: Basic {basic}\r\n")
                ? Answer("200 OK", contentType)
                : Answer("401 Unauthorized", "text/html", "WWW-Authenticate: Basic realm=\"ipcamera\"\r\n");
        }

        private static string AnswerAsRtspCamera(string request)
        {
            var target = request.Split(' ')[1];
            var hash = Hash($"{Hash($"admin:cam:{Password}")}:n1:{Hash($"DESCRIBE:{target}")}");
            return request.Contains($"response=\"{hash}\"")
                ? "RTSP/1.0 200 OK\r\nCSeq: 2\r\nContent-Type: application/sdp\r\nContent-Length: 0\r\n\r\n"
                : "RTSP/1.0 401 Unauthorized\r\nCSeq: 1\r\nWWW-Authenticate: Digest realm=\"cam\", nonce=\"n1\"\r\n\r\n";
        }

        private static string Hash(string text)
        {
            return Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
        }

        /// <summary>Answers every request with the text of the given function; closes the connection without an answer when that is null.</summary>
        private sealed class FakeCamera : IDisposable
        {
            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            private readonly System.Collections.Concurrent.ConcurrentQueue<string> requests = new System.Collections.Concurrent.ConcurrentQueue<string>();

            public FakeCamera(Func<string, string> answer)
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
                        _ = Task.Run(() => ServeAsync(client, answer));
                    }
                });
            }

            public int Port { get; }

            public IReadOnlyCollection<string> Requests => requests.ToArray();

            private async Task ServeAsync(TcpClient client, Func<string, string> answer)
            {
                try
                {
                    using (client)
                    using (var stream = client.GetStream())
                    {
                        var buffer = new byte[8192];
                        while (true)
                        {
                            var request = new StringBuilder();
                            while (!request.ToString().Contains("\r\n\r\n"))
                            {
                                var read = await stream.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false);
                                if (read == 0)
                                {
                                    return;
                                }
                                request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                            }

                            requests.Enqueue(request.ToString());
                            var text = answer(request.ToString());
                            if (text != null)
                            {
                                var bytes = Encoding.ASCII.GetBytes(text);
                                await stream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                            }
                            if (text == null || text.StartsWith("HTTP"))
                            {
                                return;
                            }
                        }
                    }
                }
                catch (System.IO.IOException)
                {
                    // The client has closed the connection.
                }
            }

            public void Dispose()
            {
                listener.Stop();
            }
        }
    }
}
