using Database.Interfaces;
using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.WebApi.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Mtf.Permissions.Enums;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;

namespace LiveView.WebApi.Tests
{
    /// <summary>The CRUD controllers with substituted repositories: no database is needed.</summary>
    [TestFixture]
    internal sealed class ApiControllerTests
    {
        private const int UserId = 7;
        private const int GroupId = 3;
        private const int PermittedCameraId = 1;
        private const int ForbiddenCameraId = 2;
        private const int InvalidCameraId = 3;
        private const string PasswordHash = "stored-password-hash";
        private const string StreamUrl = "http://admin:url-password@10.0.0.5/video";

        private static readonly string[] AppSettings =
        {
            "CameraPasswordCryptorKey", "CameraPasswordCryptorIV", "UserPasswordCryptorKey", "UserPasswordCryptorIV",
            "VideoServerPasswordCryptorKey", "VideoServerPasswordCryptorIV", "WindowsPasswordCryptorKey", "WindowsPasswordCryptorIV",
            "DatabaseServerPasswordCryptorKey", "DatabaseServerPasswordCryptorIV", "JwtSigningKey"
        };

        private readonly List<Enum> permissions = new();
        private ICameraRepository cameraRepository;
        private IUserRepository userRepository;
        private IVideoServerRepository videoServerRepository;
        private ILogRepository logRepository;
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
            factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(ReplaceServices));
            client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken());
        }

        [TearDown]
        public void TearDown()
        {
            client?.Dispose();
            factory?.Dispose();
        }

        [Test]
        public async Task ModifyingACameraKeepsTheFieldsTheApiDoesNotKnow()
        {
            permissions.Add(CameraManagementPermissions.Update);

            using var response = await client.PutAsJsonAsync(Uri("cameras/1"), new { Guid = Guid.NewGuid(), CameraName = "New name", StreamUrl, VideoServerId = 4 }).ConfigureAwait(false);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            var camera = UpdatedCamera();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(camera.CameraName, Is.EqualTo("New name"));
                Assert.That(camera.PermissionCamera, Is.EqualTo(1));
                Assert.That(camera.MotionRecording, Is.True);
                Assert.That(camera.MotionRecordingFolder, Is.EqualTo("D:\\Images"));
                Assert.That(camera.MotionPopup, Is.False);
                Assert.That(camera.CameraCredentialsId, Is.EqualTo(12));
                Assert.That(camera.Username, Is.EqualTo("user"));
                Assert.That(CameraPasswordCryptor.PasswordDecrypt(camera.EncryptedPassword), Is.EqualTo("secret"));
            }
        }

        [Test]
        public async Task TheNewCredentialsOfACameraAreStoredEncrypted()
        {
            permissions.Add(CameraManagementPermissions.Update);

            using var response = await client.PutAsJsonAsync(Uri("cameras/1"), new { Guid = Guid.NewGuid(), Username = "new user", Password = "new password" }).ConfigureAwait(false);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            var camera = UpdatedCamera();
            Assert.That(camera.Username, Is.EqualTo("new user"));
            Assert.That(CameraPasswordCryptor.PasswordDecrypt(camera.EncryptedPassword), Is.EqualTo("new password"));
        }

        [Test]
        public async Task ANewCameraIsStoredWithItsCredentialsAndTheyAreNotSentBack()
        {
            permissions.Add(CameraManagementPermissions.Create);
            Camera inserted = null;
            cameraRepository.InsertAndReturnId<int>(Arg.Do<Camera>(camera => inserted = camera)).Returns(PermittedCameraId);

            using var response = await client.PostAsJsonAsync(Uri("cameras"), new { Guid = Guid.NewGuid(), CameraName = "New", IpAddress = "10.0.0.9", StreamUrl, Username = "someone", Password = "their-password" }).ConfigureAwait(false);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(inserted.Username, Is.EqualTo("someone"));
            Assert.That(CameraPasswordCryptor.PasswordDecrypt(inserted.EncryptedPassword), Is.EqualTo("their-password"));
            Assert.That(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Does.Not.Contain("their-password").And.Not.Contain("someone"));
        }

        [TestCase("cameras/1", false, HttpStatusCode.NoContent)]
        [TestCase("cameras/1", true, HttpStatusCode.Conflict)]
        [TestCase("videoservers/4", false, HttpStatusCode.NoContent)]
        [TestCase("videoservers/4", true, HttpStatusCode.Conflict)]
        public async Task ACameraWithSavedImagesIsNotDeletedAndTheReasonIsSent(string uri, bool hasSavedImages, HttpStatusCode expected)
        {
            permissions.Add(CameraManagementPermissions.Delete);
            permissions.Add(ServerManagementPermissions.Delete);
            var cameras = List(new Camera { Id = PermittedCameraId });
            cameraRepository.SelectWhere(Arg.Any<object>()).Returns(cameras);
            cameraRepository.SelectCamerasWithSavedData(Arg.Is<IEnumerable<int>>(ids => ids.Single() == PermittedCameraId)).Returns(hasSavedImages ? cameras : List<Camera>());

            using var response = await client.DeleteAsync(Uri(uri)).ConfigureAwait(false);

            Assert.That(response.StatusCode, Is.EqualTo(expected));
            var deletions = cameraRepository.ReceivedCalls().Concat(videoServerRepository.ReceivedCalls()).Count(call => call.GetMethodInfo().Name == nameof(ICameraRepository.Delete));
            Assert.That(deletions, Is.EqualTo(hasSavedImages ? 0 : 1));
            if (hasSavedImages)
            {
                Assert.That(await response.Content.ReadAsStringAsync().ConfigureAwait(false), Does.Contain("saved images"));
            }
        }

        [Test]
        public async Task AViewerSeesOnlyThePermittedCamerasWithoutTheirUrl()
        {
            permissions.Add(CameraManagementPermissions.Select);

            var json = await client.GetStringAsync(Uri("cameras")).ConfigureAwait(false);

            Assert.That(Ids(json), Is.EqualTo(new[] { PermittedCameraId }));
            Assert.That(json, Does.Not.Contain("url-password"));
        }

        [Test]
        public async Task WhoMayModifyTheCamerasSeesAllOfThem()
        {
            permissions.Add(CameraManagementPermissions.Select);
            permissions.Add(CameraManagementPermissions.Update);

            var json = await client.GetStringAsync(Uri("cameras")).ConfigureAwait(false);

            Assert.That(Ids(json), Is.EqualTo(new[] { PermittedCameraId, ForbiddenCameraId, InvalidCameraId }));
            Assert.That(json, Does.Contain("url-password"));
        }

        [TestCase(PermittedCameraId, HttpStatusCode.OK)]
        [TestCase(ForbiddenCameraId, HttpStatusCode.NotFound)]
        [TestCase(InvalidCameraId, HttpStatusCode.NotFound)]
        public async Task AForbiddenCameraIsAnsweredAsAMissingOne(int cameraId, HttpStatusCode expected)
        {
            permissions.Add(CameraManagementPermissions.Select);

            using var response = await client.GetAsync(Uri($"cameras/{cameraId}")).ConfigureAwait(false);

            Assert.That(response.StatusCode, Is.EqualTo(expected));
        }

        [Test]
        public async Task OnlyWhoMayModifyTheCamerasGetsTheUrlOfTheirCommands()
        {
            permissions.Add(CameraManagementPermissions.Select);
            Assert.That(await client.GetStringAsync(Uri("camerafunctions")).ConfigureAwait(false), Does.Not.Contain("url-password"));

            permissions.Add(CameraManagementPermissions.Update);
            Assert.That(await client.GetStringAsync(Uri("camerafunctions")).ConfigureAwait(false), Does.Contain("url-password"));
        }

        [Test]
        public async Task ThePasswordHashOfAUserIsNotSent()
        {
            permissions.Add(UserManagementPermissions.Select);

            Assert.That(await client.GetStringAsync(Uri("users")).ConfigureAwait(false), Does.Contain("Some User").And.Not.Contain(PasswordHash));
            Assert.That(await client.GetStringAsync(Uri($"users/{UserId}")).ConfigureAwait(false), Does.Contain("Some User").And.Not.Contain(PasswordHash));
        }

        [Test]
        public async Task ModifyingAUserWithoutPasswordKeepsThePassword()
        {
            permissions.Add(UserManagementPermissions.Update);
            permissions.Add(UserManagementPermissions.Select);
            User updated = null;
            userRepository.Update(Arg.Do<User>(user => updated = user));
            var user = await client.GetFromJsonAsync<Dictionary<string, JsonElement>>(Uri($"users/{UserId}")).ConfigureAwait(false);
            user["address"] = JsonSerializer.SerializeToElement("New address");

            using var response = await client.PutAsJsonAsync(Uri($"users/{UserId}"), user).ConfigureAwait(false);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent), await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(updated.Address, Is.EqualTo("New address"));
                Assert.That(updated.EncryptedPassword, Is.EqualTo(PasswordHash));
                Assert.That(updated.LoginCredentialsId, Is.EqualTo(5));
            }
        }

        [Test]
        public async Task TheCredentialsOfAVideoServerAreStoredButNotSent()
        {
            permissions.Add(ServerManagementPermissions.Select);
            permissions.Add(ServerManagementPermissions.Update);
            VideoServer updated = null;
            videoServerRepository.Update(Arg.Do<VideoServer>(server => updated = server));

            using var response = await client.PutAsJsonAsync(Uri("videoservers/4"), new { Hostname = "recorder", WinUser = "new windows user" }).ConfigureAwait(false);
            var json = await client.GetStringAsync(Uri("videoservers")).ConfigureAwait(false);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(updated.Username, Is.EqualTo("server user"));
                Assert.That(updated.WinUser, Is.EqualTo("new windows user"));
                Assert.That(updated.VideoServerCredentialsId, Is.EqualTo(21));
                Assert.That(json, Does.Contain("recorder").And.Not.Contain("server user").And.Not.Contain("new windows user"));
            }
        }

        [Test]
        public async Task TheLogAndTheLinksOfTheMapsCannotBeModified()
        {
            permissions.Add(LogManagementPermissions.FullControl);
            permissions.Add(MapManagementPermissions.FullControl);

            using var logResponse = await client.PutAsJsonAsync(Uri("logentries/1"), new { OtherInformation = "changed" }).ConfigureAwait(false);
            using var mapResponse = await client.PutAsJsonAsync(Uri("mapactionobjects"), new { MapId = 1, ActionObjectId = 2 }).ConfigureAwait(false);

            Assert.That(logResponse.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
            Assert.That(mapResponse.StatusCode, Is.EqualTo(HttpStatusCode.MethodNotAllowed));
            logRepository.DidNotReceiveWithAnyArgs().Update(default);
        }

        private Camera UpdatedCamera()
        {
            return (Camera)cameraRepository.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(ICameraRepository.Update)).GetArguments()[0];
        }

        private static Uri Uri(string path) => new($"/api/{path}", UriKind.Relative);

        private static int[] Ids(string json)
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.EnumerateArray().Select(item => item.GetProperty("id").GetInt32()).ToArray();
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

        private static ReadOnlyCollection<T> List<T>(params T[] items) => new(items);

        private void ReplaceServices(IServiceCollection services)
        {
            var cameras = new[]
            {
                new Camera
                {
                    Id = PermittedCameraId, CameraName = "Yard", Guid = Guid.NewGuid().ToString(), PermissionCamera = 1, StreamUrl = StreamUrl,
                    EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt("user"), EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt("secret"),
                    MotionRecording = true, MotionRecordingFolder = "D:\\Images", MotionPopup = false, CameraCredentialsId = 12
                },
                new Camera { Id = ForbiddenCameraId, CameraName = "Office", Guid = Guid.NewGuid().ToString(), PermissionCamera = 2, StreamUrl = StreamUrl },
                new Camera { Id = InvalidCameraId, CameraName = "Gate", Guid = Guid.NewGuid().ToString(), PermissionCamera = 0, StreamUrl = StreamUrl }
            };
            cameraRepository = Substitute.For<ICameraRepository>();
            cameraRepository.SelectAll().Returns(List(cameras));
            cameraRepository.Select(Arg.Any<int>()).Returns(call => cameras.FirstOrDefault(camera => camera.Id == call.Arg<int>()));

            var user = new User { Id = UserId, FullName = "Some User", EncryptedUsername = UserPasswordHasher.UsernameEncrypt("name"), EncryptedPassword = PasswordHash, LoginCredentialsId = 5 };
            // The controller requires these.
            user.Address = user.Email = user.Phone = user.LicensePlate = user.Barcode = user.OtherInformation = "-";
            user.Image = new byte[] { 1 };
            userRepository = Substitute.For<IUserRepository>();
            userRepository.Select(UserId).Returns(user);
            userRepository.SelectAll().Returns(List(user));

            var videoServer = new VideoServer { Id = 4, Hostname = "recorder", EncryptedUsername = VideoServerPasswordCryptor.UsernameEncrypt("server user"), VideoServerCredentialsId = 21 };
            videoServerRepository = Substitute.For<IVideoServerRepository>();
            videoServerRepository.Select(4).Returns(videoServer);
            videoServerRepository.SelectAll().Returns(List(videoServer));

            logRepository = Substitute.For<ILogRepository>();

            var cameraFunctionRepository = Substitute.For<ICameraFunctionRepository>();
            cameraFunctionRepository.SelectAll().Returns(List(new CameraFunction { CameraId = PermittedCameraId, FunctionCallback = "http://admin:url-password@10.0.0.5/left" }));

            var groupMembers = Substitute.For<IGroupMembersRepository>();
            groupMembers.SelectWhere(Arg.Any<object>()).Returns(List(new GroupMember { UserId = UserId, GroupId = GroupId }));

            var cameraPermissions = Substitute.For<ICameraPermissionRepository>();
            cameraPermissions.SelectWhere(Arg.Any<object>()).Returns(List(
                new CameraPermission { GroupId = GroupId, CameraId = PermittedCameraId },
                new CameraPermission { GroupId = GroupId, CameraId = InvalidCameraId }));

            var permissionRepository = Substitute.For<IPermissionRepository>();
            permissionRepository.SelectWhere(Arg.Any<object>()).Returns(List<Permission>());

            var operations = Substitute.For<IOperationRepository>();
            operations.SelectWhere(Arg.Any<object>()).Returns(_ => List(permissions
                .Select(permission => new Operation { PermissionGroup = permission.GetType().Name, PermissionValue = permission.ToString() }).ToArray()));

            services.Replace(ServiceDescriptor.Singleton(cameraRepository));
            services.Replace(ServiceDescriptor.Singleton(userRepository));
            services.Replace(ServiceDescriptor.Singleton(videoServerRepository));
            services.Replace(ServiceDescriptor.Singleton(logRepository));
            services.Replace(ServiceDescriptor.Singleton(cameraFunctionRepository));
            services.Replace(ServiceDescriptor.Singleton(groupMembers));
            services.Replace(ServiceDescriptor.Singleton(cameraPermissions));
            services.Replace(ServiceDescriptor.Singleton(permissionRepository));
            services.Replace(ServiceDescriptor.Singleton(operations));
        }
    }
}
