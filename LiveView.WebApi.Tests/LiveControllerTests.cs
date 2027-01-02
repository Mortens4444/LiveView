using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Recording;
using LiveView.WebApi.Authorization;
using LiveView.WebApi.Dto;
using LiveView.WebApi.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Mtf.Network.Interfaces;
using Mtf.Permissions.Enums;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ImageCaptureServer = Mtf.Network.ImageCaptureServer;

namespace LiveView.WebApi.Tests
{
    /// <summary>The API of the phone page, with substituted repositories and a fake camera on this computer: no database is needed.</summary>
    [TestFixture]
    internal sealed class LiveControllerTests
    {
        private const int UserId = 7;
        private const int GroupId = 3;
        private const int PtzCameraId = 1;
        private const int ForbiddenCameraId = 2;
        private const int RtspCameraId = 4;
        private const int AgentCameraId = 5;
        private const int UnregisteredAgentCameraId = 6;
        private const string AgentPassword = "TEST-ONLY-AGENT-PASS";

        /// <summary>The beginning of a WebP file; the rest does not matter, nobody decodes it here.</summary>
        private static readonly byte[] AgentPicture = { (byte)'R', (byte)'I', (byte)'F', (byte)'F', 12, 0, 0, 0, (byte)'W', (byte)'E', (byte)'B', (byte)'P', (byte)'V', (byte)'P', (byte)'8', (byte)' ', 0, 0, 0, 0 };

        private static readonly string[] AppSettings =
        {
            "CameraPasswordCryptorKey", "CameraPasswordCryptorIV", "UserPasswordCryptorKey", "UserPasswordCryptorIV",
            "VideoServerPasswordCryptorKey", "VideoServerPasswordCryptorIV", "WindowsPasswordCryptorKey", "WindowsPasswordCryptorIV",
            "DatabaseServerPasswordCryptorKey", "DatabaseServerPasswordCryptorIV", "JwtSigningKey"
        };

        private readonly List<CameraManagementPermissions> permissions = new();
        private FakeCamera fakeCamera;
        private ImageCaptureServer agent;
        private int agentPort;
        private string knownAgentPassword;

        /// <summary>The program that stands for the ffmpeg of an RTSP camera: no camera and no ffmpeg are needed.</summary>
        private Func<RecorderCamera, ProcessStartInfo> createRtspProcess;
        private System.Collections.Concurrent.ConcurrentQueue<string> rtspUrls;
        private WebApplicationFactory<Program> factory;
        private HttpClient client;

        [SetUp]
        public void SetUp()
        {
            foreach (var name in AppSettings.Where(name => String.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))))
            {
                Environment.SetEnvironmentVariable(name, name.EndsWith("IV", StringComparison.Ordinal) ? "0123456789abcdef" : "0123456789abcdef0123456789abcdef");
            }

            permissions.Clear();
            fakeCamera = new FakeCamera();
            knownAgentPassword = AgentPassword;
            rtspUrls = new System.Collections.Concurrent.ConcurrentQueue<string>();
            createRtspProcess = camera => throw new IOException("ffmpeg.exe is missing");
            var imageSource = Substitute.For<IImageSource>();
            imageSource.CaptureAsync(Arg.Any<CancellationToken>()).Returns(AgentPicture);
            agent = new ImageCaptureServer(imageSource, "webcam") { FPS = 20, Password = AgentPassword };
            agentPort = ((IPEndPoint)agent.StartVideoCaptureServer(new CancellationTokenSource()).Socket.LocalEndPoint).Port;
            factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(ReplaceServices));
            client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());
        }

        [TearDown]
        public void TearDown()
        {
            client?.Dispose();
            factory?.Dispose();
            fakeCamera.Dispose();
            agent.Dispose();
        }

        [TestCase("/api/live/cameras")]
        [TestCase("/api/live/cameras/1/stream")]
        public async Task WithoutLoginNothingIsAnswered(string path)
        {
            client.DefaultRequestHeaders.Authorization = null;
            using var response = await client.GetAsync(new Uri(path, UriKind.Relative)).ConfigureAwait(false);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        [Test]
        public async Task ThePhonePageIsServedWithoutLogin()
        {
            client.DefaultRequestHeaders.Authorization = null;
            var html = await client.GetStringAsync(new Uri("/mobile/", UriKind.Relative)).ConfigureAwait(false);
            Assert.That(html, Does.Contain("app.js"));
        }

        [Test]
        public async Task OnlyThePermittedCamerasAndFunctionsAreListed()
        {
            permissions.Add(CameraManagementPermissions.Pan);

            var cameras = await client.GetFromJsonAsync<List<LiveCameraDto>>(new Uri("/api/live/cameras", UriKind.Relative)).ConfigureAwait(false);

            Assert.That(cameras.Select(camera => camera.Id), Is.EquivalentTo(new[] { PtzCameraId, RtspCameraId, AgentCameraId, UnregisteredAgentCameraId }));
            var ptzCamera = cameras.Single(camera => camera.Id == PtzCameraId);
            Assert.That(ptzCamera.CanView, Is.True);
            Assert.That(ptzCamera.Functions, Is.EquivalentTo(new[] { "PTZ_Stop", "PTZ_Left" }));
            Assert.That(cameras.Single(camera => camera.Id == RtspCameraId).CanView, Is.True);
            Assert.That(cameras.Single(camera => camera.Id == AgentCameraId).CanView, Is.True);
            Assert.That(cameras.Single(camera => camera.Id == UnregisteredAgentCameraId).CanView, Is.False);
        }

        [Test]
        public async Task TheListHoldsNoAddressOfACamera()
        {
            var json = await client.GetStringAsync(new Uri("/api/live/cameras", UriKind.Relative)).ConfigureAwait(false);
            Assert.That(json, Does.Not.Contain("127.0.0.1").And.Not.Contain("secret"));
        }

        [Test]
        public async Task TheStreamOfTheCameraIsPassedOn()
        {
            using var response = await client.GetAsync(new Uri($"/api/live/cameras/{PtzCameraId}/stream", UriKind.Relative), HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("multipart/x-mixed-replace"));

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            var expected = Encoding.Latin1.GetBytes($"--frame\r\nContent-Type: image/jpeg\r\nContent-Length: {FakeCamera.Jpeg.Length}\r\n\r\n").Concat(FakeCamera.Jpeg).ToArray();
            var received = new byte[expected.Length];
            await stream.ReadExactlyAsync(received, timeout.Token).ConfigureAwait(false);

            Assert.That(received, Is.EqualTo(expected));
            Assert.That(fakeCamera.Requests.Single(), Is.EqualTo("/video user:secret"));
        }

        [Test]
        public async Task ThePictureOfAnAgentIsPassedOn()
        {
            using var response = await client.GetAsync(new Uri($"/api/live/cameras/{AgentCameraId}/stream", UriKind.Relative), HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            var expected = Encoding.Latin1.GetBytes($"--frame\r\nContent-Type: image/webp\r\nContent-Length: {AgentPicture.Length}\r\n\r\n").Concat(AgentPicture).ToArray();
            var received = new byte[expected.Length];
            await stream.ReadExactlyAsync(received, timeout.Token).ConfigureAwait(false);

            Assert.That(received, Is.EqualTo(expected));
        }

        [Test]
        public async Task TheRtspStreamOfTheCameraIsPassedOn()
        {
            createRtspProcess = camera => CreateProcess("$o=[Console]::OpenStandardOutput(); $o.Write([byte[]](255,216,1,2,3,255,217),0,7); $o.Flush(); Start-Sleep 60");

            using var response = await client.GetAsync(new Uri($"/api/live/cameras/{RtspCameraId}/stream", UriKind.Relative), HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("multipart/x-mixed-replace"));

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            var expected = Encoding.Latin1.GetBytes($"--frame\r\nContent-Type: image/jpeg\r\nContent-Length: {FakeCamera.Jpeg.Length}\r\n\r\n").Concat(FakeCamera.Jpeg).ToArray();
            var received = new byte[expected.Length];
            await stream.ReadExactlyAsync(received, timeout.Token).ConfigureAwait(false);

            Assert.That(received, Is.EqualTo(expected));
            Assert.That(rtspUrls, Is.EqualTo(new[] { "rtsp://user:secret@127.0.0.1/live" }));
        }

        /// <summary>The phone page opens a lost stream again every few seconds, and many cameras lock themselves after a few refused logins.</summary>
        [Test]
        public async Task ARefusedRtspLoginIsNotTriedAgain()
        {
            createRtspProcess = camera => CreateProcess("[Console]::Error.WriteLine('[rtsp @ 01] method DESCRIBE failed: 401 Unauthorized')");
            var uri = new Uri($"/api/live/cameras/{RtspCameraId}/stream", UriKind.Relative);

            using (var first = await client.GetAsync(uri).ConfigureAwait(false))
            {
                Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                Assert.That(await first.Content.ReadAsByteArrayAsync().ConfigureAwait(false), Is.Empty);
            }

            for (var i = 0; i < 2; i++)
            {
                using var next = await client.GetAsync(uri).ConfigureAwait(false);
                Assert.That(next.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
            }

            Assert.That(rtspUrls, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task AnRtspCameraWithoutFfmpegIsReported()
        {
            using var response = await client.GetAsync(new Uri($"/api/live/cameras/{RtspCameraId}/stream", UriKind.Relative)).ConfigureAwait(false);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
        }

        [Test]
        public async Task AnAgentWithAnotherPasswordIsReported()
        {
            knownAgentPassword = "TEST-ONLY-OTHER-PASS";
            using var response = await client.GetAsync(new Uri($"/api/live/cameras/{AgentCameraId}/stream", UriKind.Relative)).ConfigureAwait(false);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
        }

        [TestCase(UnregisteredAgentCameraId, HttpStatusCode.UnsupportedMediaType)]
        [TestCase(ForbiddenCameraId, HttpStatusCode.NotFound)]
        [TestCase(99, HttpStatusCode.NotFound)]
        public async Task ACameraThatCannotBeWatchedHasNoStream(int cameraId, HttpStatusCode expected)
        {
            using var response = await client.GetAsync(new Uri($"/api/live/cameras/{cameraId}/stream", UriKind.Relative)).ConfigureAwait(false);
            Assert.That(response.StatusCode, Is.EqualTo(expected));
        }

        [Test]
        public async Task ACameraThatDoesNotAnswerIsReported()
        {
            fakeCamera.Dispose();
            using var response = await client.GetAsync(new Uri($"/api/live/cameras/{PtzCameraId}/stream", UriKind.Relative)).ConfigureAwait(false);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadGateway));
        }

        [Test]
        public async Task APermittedFunctionIsSentToTheCamera()
        {
            permissions.Add(CameraManagementPermissions.Pan);
            Assert.That(await SendAsync(PtzCameraId, "PTZ_Left").ConfigureAwait(false), Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(fakeCamera.Requests, Is.EqualTo(new[] { "/left user:secret" }));
        }

        [TestCase(PtzCameraId, "PTZ_Up", HttpStatusCode.Forbidden, TestName = "No tilt permission")]
        [TestCase(PtzCameraId, "Reboot", HttpStatusCode.Forbidden, TestName = "Not a PTZ function")]
        [TestCase(PtzCameraId, "PTZ_Right", HttpStatusCode.NotFound, TestName = "The camera has no such function")]
        [TestCase(ForbiddenCameraId, "PTZ_Left", HttpStatusCode.NotFound, TestName = "No permission for the camera")]
        public async Task AFunctionIsNotSentToTheCamera(int cameraId, string function, HttpStatusCode expected)
        {
            permissions.Add(CameraManagementPermissions.Pan);
            Assert.That(await SendAsync(cameraId, function).ConfigureAwait(false), Is.EqualTo(expected));
            Assert.That(fakeCamera.Requests, Is.Empty);
        }

        [Test]
        public async Task TooManyLoginsAreRefused()
        {
            var statuses = new List<HttpStatusCode>();
            for (var i = 0; i < 11; i++)
            {
                using var response = await client.PostAsJsonAsync(new Uri("/api/auth/login", UriKind.Relative), new LoginRequest { Username = "admin", Password = "guess" }).ConfigureAwait(false);
                statuses.Add(response.StatusCode);
            }

            Assert.That(statuses.Take(10), Is.All.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(statuses[10], Is.EqualTo(HttpStatusCode.TooManyRequests));
        }

        private async Task<HttpStatusCode> SendAsync(int cameraId, string function)
        {
            using var response = await client.PostAsync(new Uri($"/api/live/cameras/{cameraId}/functions/{function}", UriKind.Relative), null).ConfigureAwait(false);
            return response.StatusCode;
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

        private string CreateToken()
        {
            var signingKey = factory.Services.GetRequiredService<JwtOptions>().SigningKey;
            return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
                JwtOptions.Issuer,
                JwtOptions.Audience,
                new[] { new Claim(ClaimTypes.NameIdentifier, UserId.ToString(CultureInfo.InvariantCulture)) },
                expires: DateTime.UtcNow.AddMinutes(5),
                signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256)));
        }

        private void ReplaceServices(IServiceCollection services)
        {
            var cameras = new[]
            {
                new Camera
                {
                    Id = PtzCameraId, CameraName = "Yard", PermissionCamera = 1, StreamUrl = $"http://{{username}}:{{password}}@{{ip_address}}:{fakeCamera.Port}/video",
                    IpAddress = "127.0.0.1", EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt("user"), EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt("secret")
                },
                new Camera { Id = ForbiddenCameraId, CameraName = "Office", PermissionCamera = 2, StreamUrl = $"http://127.0.0.1:{fakeCamera.Port}/video" },
                new Camera
                {
                    Id = RtspCameraId, CameraName = "Gate", PermissionCamera = 3, StreamUrl = "rtsp://{username}:{password}@{ip_address}/live",
                    IpAddress = "127.0.0.1", EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt("user"), EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt("secret")
                },
                new Camera { Id = AgentCameraId, CameraName = "Laptop", PermissionCamera = 4, FullscreenMode = CameraMode.VideoSource, StreamUrl = "127.0.0.1|webcam" },
                new Camera { Id = UnregisteredAgentCameraId, CameraName = "Old laptop", PermissionCamera = 5, FullscreenMode = CameraMode.VideoSource, StreamUrl = "127.0.0.1|old webcam" }
            };
            var functions = new[] { CameraFunctionType.PTZ_Stop, CameraFunctionType.PTZ_Up, CameraFunctionType.PTZ_Left, CameraFunctionType.PTZ_Load_Preset_1, CameraFunctionType.Reboot }
                .Select(function => new CameraFunction
                {
                    CameraId = PtzCameraId,
                    FunctionId = function,
                    FunctionCallback = $"http://{{username}}:{{password}}@{{ip_address}}:{fakeCamera.Port}/{function.ToString().Split('_').Last().ToLowerInvariant()}"
                }).ToArray();

            var users = Substitute.For<IUserRepository>();
            users.Select(UserId).Returns(new User { Id = UserId });
            users.Login(default, default).ReturnsForAnyArgs((User)null);

            var cameraRepository = Substitute.For<ICameraRepository>();
            cameraRepository.SelectAll().Returns(new ReadOnlyCollection<Camera>(cameras));
            cameraRepository.Select(Arg.Any<int>()).Returns(call => cameras.FirstOrDefault(camera => camera.Id == call.Arg<int>()));

            var cameraFunctionRepository = Substitute.For<ICameraFunctionRepository>();
            cameraFunctionRepository.SelectAll().Returns(new ReadOnlyCollection<CameraFunction>(functions));
            cameraFunctionRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<CameraFunction>(functions));

            var videoSources = Substitute.For<IVideoSourceRepository>();
            videoSources.SelectVideoSourceAndAgentInfoByName("127.0.0.1", "webcam")
                .Returns(new Tuple<Agent, VideoSource>(new Agent { ServerIp = "127.0.0.1" }, new VideoSource { Name = "webcam", Port = agentPort }));
            videoSources.SelectVideoSourceAndAgentInfoByName("127.0.0.1", "old webcam").Returns((Tuple<Agent, VideoSource>)null);

            var groupMembers = Substitute.For<IGroupMembersRepository>();
            groupMembers.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<GroupMember>(new[] { new GroupMember { UserId = UserId, GroupId = GroupId } }));

            var cameraPermissions = Substitute.For<ICameraPermissionRepository>();
            cameraPermissions.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<CameraPermission>(new[]
            {
                new CameraPermission { GroupId = GroupId, CameraId = PtzCameraId },
                new CameraPermission { GroupId = GroupId, CameraId = RtspCameraId },
                new CameraPermission { GroupId = GroupId, CameraId = AgentCameraId },
                new CameraPermission { GroupId = GroupId, CameraId = UnregisteredAgentCameraId }
            }));

            var permissionRepository = Substitute.For<IPermissionRepository>();
            permissionRepository.SelectWhere(Arg.Any<object>()).Returns(new ReadOnlyCollection<Permission>(Array.Empty<Permission>()));

            var operations = Substitute.For<IOperationRepository>();
            operations.SelectWhere(Arg.Any<object>()).Returns(_ => new ReadOnlyCollection<Operation>(permissions
                .Select(permission => new Operation { PermissionGroup = nameof(CameraManagementPermissions), PermissionValue = permission.ToString() }).ToArray()));

            services.Replace(ServiceDescriptor.Singleton(users));
            services.Replace(ServiceDescriptor.Singleton(cameraRepository));
            services.Replace(ServiceDescriptor.Singleton(cameraFunctionRepository));
            services.Replace(ServiceDescriptor.Singleton(videoSources));
            services.Replace(ServiceDescriptor.Singleton(groupMembers));
            services.Replace(ServiceDescriptor.Singleton(cameraPermissions));
            services.Replace(ServiceDescriptor.Singleton(permissionRepository));
            services.Replace(ServiceDescriptor.Singleton(operations));
            services.Replace(ServiceDescriptor.Singleton(new LiveCameraStream(_ => null, () => knownAgentPassword, camera =>
            {
                rtspUrls.Enqueue(camera.Url);
                return createRtspProcess(camera);
            })));
        }

        /// <summary>Sends an MJPEG stream at /video, accepts everything else as a command, and remembers the requests with their credentials.</summary>
        private sealed class FakeCamera : IDisposable
        {
            public static readonly byte[] Jpeg = { 0xFF, 0xD8, 1, 2, 3, 0xFF, 0xD9 };

            private readonly HttpListener listener;

            public FakeCamera()
            {
                using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
                {
                    probe.Start();
                    Port = ((IPEndPoint)probe.LocalEndpoint).Port;
                }

                listener = new HttpListener { AuthenticationSchemes = AuthenticationSchemes.Basic };
                listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
                listener.Start();
                _ = Task.Run(ServeAsync);
            }

            public int Port { get; }

            public System.Collections.Concurrent.ConcurrentQueue<string> Requests { get; } = new();

            public void Dispose() => listener.Close();

            private async Task ServeAsync()
            {
                try
                {
                    while (true)
                    {
                        var context = await listener.GetContextAsync().ConfigureAwait(false);
                        var identity = (HttpListenerBasicIdentity)context.User.Identity;
                        Requests.Enqueue($"{context.Request.Url.AbsolutePath} {identity.Name}:{identity.Password}");
                        if (context.Request.Url.AbsolutePath == "/video")
                        {
                            context.Response.ContentType = "multipart/x-mixed-replace; boundary=image";
                            context.Response.SendChunked = true;
                            _ = Task.Run(() => SendImagesAsync(context.Response.OutputStream));
                        }
                        else
                        {
                            context.Response.Close();
                        }
                    }
                }
                catch (Exception ex) when (ex is HttpListenerException || ex is ObjectDisposedException || ex is InvalidOperationException)
                {
                    // Closed.
                }
            }

            private static async Task SendImagesAsync(Stream output)
            {
                try
                {
                    while (true)
                    {
                        await output.WriteAsync(Encoding.ASCII.GetBytes("--image\r\nContent-Type: image/jpeg\r\n\r\n")).ConfigureAwait(false);
                        await output.WriteAsync(Jpeg).ConfigureAwait(false);
                        await output.FlushAsync().ConfigureAwait(false);
                        await Task.Delay(50).ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (ex is HttpListenerException || ex is ObjectDisposedException || ex is InvalidOperationException || ex is IOException)
                {
                    // The viewer disconnected.
                }
            }
        }
    }
}
