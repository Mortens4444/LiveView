using LiveView.Recording;
using NUnit.Framework;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class OnvifPtzTests
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        [TestCase("left", "x=\"-0.5\" y=\"0.0\"")]
        [TestCase("up-right", "x=\"0.5\" y=\"0.5\"")]
        [TestCase("down", "x=\"0.0\" y=\"-0.5\"")]
        [TestCase("zoom-in", "Zoom x=\"0.5\"")]
        public async Task TheCameraMoves(string command, string expected)
        {
            using (var camera = new OnvifCamera())
            {
                Assert.That(await SendAsync(camera, command).ConfigureAwait(false), Is.Null);

                var move = camera.Commands.Single();
                Assert.That(move, Does.StartWith("ContinuousMove").And.Contain(expected).And.Contain("PT10S").And.Contain("PROFILE_PTZ"));
                Assert.That(move.Contains("PanTilt", StringComparison.Ordinal), Is.EqualTo(!command.StartsWith("zoom", StringComparison.Ordinal)));
            }
        }

        [Test]
        public async Task TheCameraIsAskedForItsServicesOnlyOnce()
        {
            using (var camera = new OnvifCamera())
            {
                foreach (var command in new[] { "left", "stop", "right", "stop" })
                {
                    Assert.That(await SendAsync(camera, command).ConfigureAwait(false), Is.Null);
                }

                Assert.That(camera.Commands.Select(GetName), Is.EqualTo(new[] { "ContinuousMove", "Stop", "ContinuousMove", "Stop" }));
                Assert.That(camera.Questions.Count(question => question == "GetProfiles"), Is.EqualTo(1));
            }
        }

        /// <summary>The Arenti P2F ignores a new direction while it turns.</summary>
        [Test]
        public async Task ATurningCameraIsStoppedBeforeItGetsAnotherCommand()
        {
            using (var camera = new OnvifCamera())
            {
                foreach (var command in new[] { "left", "left", "right", "stop", "up" })
                {
                    Assert.That(await SendAsync(camera, command).ConfigureAwait(false), Is.Null);
                }

                Assert.That(camera.Commands.Select(GetName), Is.EqualTo(new[] { "ContinuousMove", "ContinuousMove", "Stop", "ContinuousMove", "Stop", "ContinuousMove" }));
            }
        }

        /// <summary>Some cameras of Meari (Arenti, CloudEdge) answer "Action Not Implemented" to Stop.</summary>
        [Test]
        public async Task ACameraThatDoesNotKnowStopGetsAMoveWithoutSpeed()
        {
            using (var camera = new OnvifCamera { KnowsStop = false })
            {
                foreach (var command in new[] { "left", "stop", "right", "stop" })
                {
                    Assert.That(await SendAsync(camera, command).ConfigureAwait(false), Is.Null);
                }

                Assert.That(camera.Commands.Select(GetName), Is.EqualTo(new[] { "ContinuousMove", "Stop", "ContinuousMove", "ContinuousMove", "ContinuousMove" }), "it is asked to Stop only once");
                Assert.That(camera.Commands.Last(), Does.Contain("x=\"0.0\" y=\"0.0\""));
            }
        }

        /// <summary>Many cameras lock themselves after a few refused logins.</summary>
        [Test]
        public async Task ARefusedLoginIsNotTriedAgain()
        {
            using (var camera = new OnvifCamera())
            {
                var url = $"onvif://admin:wrong@127.0.0.1:{camera.Port}/ptz/left";

                Assert.That(await OnvifPtz.SendAsync(url, Timeout).ConfigureAwait(false), Is.EqualTo("The camera refuses the username or the password."));
                Assert.That(await OnvifPtz.SendAsync(url, Timeout).ConfigureAwait(false), Does.Contain("not asked again for 10 minutes"));

                Assert.That(camera.RefusedLogins, Is.EqualTo(1));
                Assert.That(camera.Commands, Is.Empty);
                Assert.That(await SendAsync(camera, "left").ConfigureAwait(false), Is.Null, "another password is tried");
            }
        }

        [Test]
        public async Task TheClockOfTheCameraMayBeWrong()
        {
            using (var camera = new OnvifCamera { ClockDifference = TimeSpan.FromHours(-8) })
            {
                Assert.That(await SendAsync(camera, "left").ConfigureAwait(false), Is.Null);
            }
        }

        [Test]
        public async Task APresetIsStoredAndFoundByItsName()
        {
            using (var camera = new OnvifCamera())
            {
                Assert.That(await SendAsync(camera, "preset/2").ConfigureAwait(false), Is.EqualTo("The camera has no preset 2."));
                Assert.That(await SendAsync(camera, "save/2").ConfigureAwait(false), Is.Null);
                Assert.That(await SendAsync(camera, "preset/2").ConfigureAwait(false), Is.Null);
                Assert.That(await SendAsync(camera, "save/2").ConfigureAwait(false), Is.Null);
                Assert.That(await SendAsync(camera, "home").ConfigureAwait(false), Is.Null);

                Assert.That(camera.Commands.Select(GetName), Is.EqualTo(new[] { "SetPreset", "GotoPreset", "SetPreset", "GotoHomePosition" }));
                Assert.That(camera.Commands.ElementAt(1), Does.Contain("token_0"));
                Assert.That(camera.Presets, Has.Count.EqualTo(1), "the second save replaced it");
            }
        }

        [TestCase("dance")]
        [TestCase("preset/x")]
        [TestCase("preset")]
        public async Task AnUnknownCommandIsNotSent(string command)
        {
            using (var camera = new OnvifCamera())
            {
                Assert.That(await SendAsync(camera, command).ConfigureAwait(false), Is.EqualTo("The ONVIF command is not known."));
                Assert.That(camera.Commands, Is.Empty);
            }
        }

        [Test]
        public async Task ACameraThatCannotBeMovedIsRecognized()
        {
            using (var camera = new OnvifCamera())
            using (var fixedCamera = new OnvifCamera { HasPtz = false })
            {
                Assert.That(await OnvifPtz.IsSupportedAsync($"onvif://127.0.0.1:{camera.Port}", Timeout).ConfigureAwait(false), Is.True);
                Assert.That(await OnvifPtz.IsSupportedAsync($"onvif://127.0.0.1:{fixedCamera.Port}", Timeout).ConfigureAwait(false), Is.False);
                Assert.That(await SendAsync(fixedCamera, "left").ConfigureAwait(false), Is.EqualTo("The camera answered: it cannot be moved with ONVIF."));
                Assert.That(camera.RefusedLogins + fixedCamera.RefusedLogins, Is.Zero);
            }
        }

        [Test]
        public async Task ACameraThatDoesNotAnswerIsReportedWithoutTheUrl()
        {
            Assert.That(await OnvifPtz.IsSupportedAsync("onvif://127.0.0.1:9", TimeSpan.FromSeconds(3)).ConfigureAwait(false), Is.False);
            Assert.That(await CameraCommandSender.SendAsync("onvif://admin:secret@127.0.0.1:9/ptz/left").ConfigureAwait(false), Does.StartWith("The camera did not answer").And.Not.Contain("secret"));
        }

        [TestCase("http://192.0.2.1/ptz/left", false)]
        [TestCase("onvif://192.0.2.1:8000/ptz/left", true)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void TheUrlOfACommand(string url, bool expected)
        {
            Assert.That(OnvifPtz.IsCommand(url), Is.EqualTo(expected));
        }

        private static Task<string> SendAsync(OnvifCamera camera, string command)
        {
            return OnvifPtz.SendAsync($"onvif://admin:{Uri.EscapeDataString(OnvifCamera.Password)}@127.0.0.1:{camera.Port}/ptz/{command}", Timeout);
        }

        private static string GetName(string command) => command.Split(' ')[0];

        private sealed class OnvifCamera : IDisposable
        {
            public const string Password = "te@st/1&<";

            private readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);

            public OnvifCamera()
            {
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                _ = Task.Run(AcceptAsync);
            }

            public int Port { get; }

            public bool HasPtz { get; set; } = true;

            public bool KnowsStop { get; set; } = true;

            public TimeSpan ClockDifference { get; set; }

            public int RefusedLogins { get; private set; }

            public ConcurrentQueue<string> Questions { get; } = new ConcurrentQueue<string>();

            /// <summary>Name of the operation, a space and its content.</summary>
            public ConcurrentQueue<string> Commands { get; } = new ConcurrentQueue<string>();

            public List<string> Presets { get; } = new List<string>();

            public void Dispose() => listener.Stop();

            private async Task AcceptAsync()
            {
                try
                {
                    while (true)
                    {
                        using (var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false))
                        using (var stream = client.GetStream())
                        {
                            var request = await ReadRequestAsync(stream).ConfigureAwait(false);
                            var (status, body) = Answer(request);
                            var bytes = Encoding.UTF8.GetBytes($"<?xml version=\"1.0\"?><s:Envelope xmlns:s=\"http://www.w3.org/2003/05/soap-envelope\" xmlns:tt=\"http://www.onvif.org/ver10/schema\" xmlns:trt=\"http://www.onvif.org/ver10/media/wsdl\" xmlns:tptz=\"http://www.onvif.org/ver20/ptz/wsdl\" xmlns:ter=\"http://www.onvif.org/ver10/error\"><s:Body>{body}</s:Body></s:Envelope>");
                            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: application/soap+xml\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n")).ConfigureAwait(false);
                            await stream.WriteAsync(bytes).ConfigureAwait(false);
                        }
                    }
                }
                catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException || ex is IOException)
                {
                    // The test is over.
                }
            }

            private static async Task<string> ReadRequestAsync(NetworkStream stream)
            {
                var request = new StringBuilder();
                var buffer = new byte[8192];
                while (true)
                {
                    var text = request.ToString();
                    var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    var length = Regex.Match(text, @"Content-Length: (\d+)", RegexOptions.IgnoreCase);
                    if (end >= 0 && text.Length >= end + 4 + (length.Success ? Int32.Parse(length.Groups[1].Value) : 0))
                    {
                        return text;
                    }

                    var read = await stream.ReadAsync(buffer).ConfigureAwait(false);
                    if (read == 0)
                    {
                        return text;
                    }

                    request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }
            }

            private (string Status, string Body) Answer(string request)
            {
                var operation = Regex.Match(request, @"Body><(\w+) xmlns=""[^""]*""(.*?)</(\w+:)?Body>", RegexOptions.Singleline);
                if (!operation.Success)
                {
                    operation = Regex.Match(request, @"<(?:\w+:)?Body><(?:\w+:)?(\w+)(.*?)</(\w+:)?Body>", RegexOptions.Singleline);
                }

                var name = operation.Groups[1].Value;
                Questions.Enqueue(name);
                switch (name)
                {
                    case "GetCapabilities":
                        // The address is the one behind a router.
                        return ("200 OK", $"<Capabilities><tt:Media><tt:XAddr>http://10.9.9.9:8000/onvif/media</tt:XAddr></tt:Media>{(HasPtz ? "<tt:PTZ><tt:XAddr>http://10.9.9.9:8000/onvif/ptz</tt:XAddr></tt:PTZ>" : String.Empty)}</Capabilities>");
                    case "GetSystemDateAndTime":
                        var now = DateTime.UtcNow + ClockDifference;
                        return ("200 OK", $"<x><tt:UTCDateTime><tt:Time><tt:Hour>{now.Hour}</tt:Hour><tt:Minute>{now.Minute}</tt:Minute><tt:Second>{now.Second}</tt:Second></tt:Time><tt:Date><tt:Year>{now.Year}</tt:Year><tt:Month>{now.Month}</tt:Month><tt:Day>{now.Day}</tt:Day></tt:Date></tt:UTCDateTime></x>");
                }

                if (!IsLoginRight(request))
                {
                    RefusedLogins++;
                    return ("400 Bad Request", "<s:Fault><s:Code><s:Value>s:Sender</s:Value><s:Subcode><s:Value>ter:NotAuthorized</s:Value></s:Subcode></s:Code><s:Reason><s:Text>Sender not authorized</s:Text></s:Reason></s:Fault>");
                }

                switch (name)
                {
                    case "GetProfiles":
                        return ("200 OK", "<trt:GetProfilesResponse><trt:Profiles token=\"PROFILE_0\"/><trt:Profiles token=\"PROFILE_PTZ\"><tt:PTZConfiguration/></trt:Profiles></trt:GetProfilesResponse>");
                    case "GetPresets":
                        return ("200 OK", $"<x>{String.Concat(Presets.Select((preset, index) => $"<tptz:Preset token=\"token_{index}\"><tt:Name>{preset}</tt:Name></tptz:Preset>"))}</x>");
                }

                Commands.Enqueue($"{name} {operation.Groups[2].Value}");
                if (name == "Stop" && !KnowsStop)
                {
                    return ("400 Bad Request", "<s:Fault><s:Code><s:Value>s:Receiver</s:Value><s:Subcode><s:Value>ter:ActionNotSupported</s:Value></s:Subcode></s:Code><s:Reason><s:Text>Action Not Implemented</s:Text></s:Reason></s:Fault>");
                }

                if (name == "SetPreset" && !request.Contains("PresetToken", StringComparison.Ordinal))
                {
                    Presets.Add(Regex.Match(request, "PresetName>([^<]*)<").Groups[1].Value);
                }

                return ("200 OK", $"<{name}Response/>");
            }

            private bool IsLoginRight(string request)
            {
                string Get(string name) => Regex.Match(request, $"<(?:\\w+:)?{name}(?: [^>]*)?>([^<]*)<").Groups[1].Value;
                var created = Get("Created");
                if (!DateTime.TryParse(created, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var time) || (DateTime.UtcNow + ClockDifference - time).Duration() > TimeSpan.FromMinutes(1))
                {
                    return false;
                }

                var digest = SHA1.HashData(Convert.FromBase64String(Get("Nonce")).Concat(Encoding.UTF8.GetBytes(created + Password)).ToArray());
                return Get("Username") == "admin" && Get("Password") == Convert.ToBase64String(digest);
            }
        }
    }
}
