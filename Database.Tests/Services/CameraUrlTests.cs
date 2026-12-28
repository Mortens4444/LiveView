using Database.Models;
using Database.Services;
using Database.Services.PasswordHashers;
using NUnit.Framework;
using System;

namespace Database.Tests.Services
{
    [TestFixture]
    public class CameraUrlTests
    {
        [TestCase("rtsp://{username}:{password}@10.0.0.2/stream", ExpectedResult = "rtsp://admin:secret@10.0.0.2/stream")]
        [TestCase("http://10.0.0.2/ptz.cgi?user={username}&pwd={password}", ExpectedResult = "http://10.0.0.2/ptz.cgi?user=admin&pwd=secret")]
        [TestCase("http://10.0.0.2/{Username}/{PASSWORD}/{username}", ExpectedResult = "http://10.0.0.2/admin/secret/admin")]
        [TestCase("rtsp://{username}:{password}@{ip_address}:554/stream", ExpectedResult = "rtsp://admin:secret@10.0.0.9:554/stream")]
        [TestCase("http://user:pass@10.0.0.2/video", ExpectedResult = "http://user:pass@10.0.0.2/video")]
        [TestCase("10.0.0.2|Webcam", ExpectedResult = "10.0.0.2|Webcam")]
        [TestCase("", ExpectedResult = "")]
        [TestCase(null, ExpectedResult = null)]
        public string ThePlaceholdersAreReplaced(string url)
        {
            return CameraUrl.Resolve(url, CreateCamera("admin", "secret"));
        }

        [TestCase("http://127.0.0.1:4447/screen/1", ExpectedResult = "http://admin:secret@127.0.0.1:4447/screen/1")]
        [TestCase("rtsp://{ip_address}/stream?channel=1", ExpectedResult = "rtsp://admin:secret@10.0.0.9/stream?channel=1")]
        [TestCase("http://10.0.0.2/a@b", ExpectedResult = "http://admin:secret@10.0.0.2/a@b")]
        [TestCase("http://user:pass@10.0.0.2/video", ExpectedResult = "http://user:pass@10.0.0.2/video")]
        [TestCase("http://10.0.0.2/video?user=other&pwd=x", ExpectedResult = "http://10.0.0.2/video?user=other&pwd=x")]
        [TestCase("http://10.0.0.2/video?user={username}&pwd={password}", ExpectedResult = "http://10.0.0.2/video?user=admin&pwd=secret")]
        [TestCase("10.0.0.2|Webcam", ExpectedResult = "10.0.0.2|Webcam")]
        public string AStreamWithoutLoginDataGetsTheOnesOfTheCamera(string url)
        {
            var camera = CreateCamera("admin", "secret");
            camera.StreamUrl = url;
            return CameraUrl.Resolve(url, camera);
        }

        [Test]
        public void ACameraWithoutUsernameKeepsItsStreamUrl()
        {
            Assert.That(CameraUrl.Resolve("http://10.0.0.2/video", new Camera { StreamUrl = "http://10.0.0.2/video" }), Is.EqualTo("http://10.0.0.2/video"));
        }

        [Test]
        public void SpecialCharactersOfTheCredentialsAreEscaped()
        {
            var url = CameraUrl.Resolve("http://{username}:{password}@10.0.0.2/video", CreateCamera("{password}", "p@s:s/w&o#r%d"));

            var uri = new Uri(url);
            Assert.That(uri.Host, Is.EqualTo("10.0.0.2"));
            var credentials = uri.UserInfo.Split(':');
            Assert.That(credentials, Has.Length.EqualTo(2));
            Assert.That(Uri.UnescapeDataString(credentials[0]), Is.EqualTo("{password}"));
            Assert.That(Uri.UnescapeDataString(credentials[1]), Is.EqualTo("p@s:s/w&o#r%d"));
        }

        [Test]
        public void TheDisplayTextHoldsTheIpAddressButNoCredentials()
        {
            Assert.That(CameraUrl.GetDisplayText("rtsp://{username}:{password}@{ip_address}/stream", CreateCamera("admin", "secret")), Is.EqualTo("rtsp://{username}:{password}@10.0.0.9/stream"));
        }

        [Test]
        public void ACameraWithoutCredentialsGivesEmptyOnes()
        {
            Assert.That(CameraUrl.Resolve("http://10.0.0.2/?user={username}&pwd={password}", new Camera()), Is.EqualTo("http://10.0.0.2/?user=&pwd="));
        }

        [Test]
        public void WithoutACameraTheUrlIsNotChanged()
        {
            Assert.That(CameraUrl.Resolve("http://{username}:{password}@10.0.0.2/", null), Is.EqualTo("http://{username}:{password}@10.0.0.2/"));
        }

        private static Camera CreateCamera(string username, string password)
        {
            return new Camera
            {
                IpAddress = "10.0.0.9",
                EncryptedUsername = CameraPasswordCryptor.UsernameEncrypt(username),
                EncryptedPassword = CameraPasswordCryptor.PasswordEncrypt(password)
            };
        }
    }
}
