using LiveView.Core.Services;
using LiveView.WebApi.Services;
using NUnit.Framework;
using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace LiveView.WebApi.Tests
{
    /// <summary>The web server when LiveView starts it. Nothing is started and the certificate store is not changed.</summary>
    [TestFixture]
    [NonParallelizable]
    internal sealed class WebServerTests
    {
        private const string JwtSigningKey = "JwtSigningKey";
        private const string CipherKey = "UserPasswordCryptorKey";
        private const string ConnectionString = "Server=test;Database=LiveView";

        private string previousJwtSigningKey;
        private string previousCipherKey;

        [SetUp]
        public void SetUp()
        {
            previousJwtSigningKey = Environment.GetEnvironmentVariable(JwtSigningKey);
            previousCipherKey = Environment.GetEnvironmentVariable(CipherKey);
        }

        [TearDown]
        public void TearDown()
        {
            Environment.SetEnvironmentVariable(JwtSigningKey, previousJwtSigningKey);
            Environment.SetEnvironmentVariable(CipherKey, previousCipherKey);
        }

        [Test]
        public void TheWebServerGetsTheDatabaseAndTheCipherKeysOfLiveView()
        {
            Environment.SetEnvironmentVariable(CipherKey, "0123456789abcdef");

            var startInfo = WebServer.CreateStartInfo(@"C:\LiveView\WebApi", ConnectionString);

            Assert.That(startInfo.FileName, Is.EqualTo(Path.Combine(@"C:\LiveView\WebApi", WebServer.Exe)));
            Assert.That(startInfo.WorkingDirectory, Is.EqualTo(@"C:\LiveView\WebApi"));
            Assert.That(startInfo.CreateNoWindow, Is.True);
            Assert.That(startInfo.Environment[WebServer.ConnectionStringVariable], Is.EqualTo(ConnectionString));
            Assert.That(startInfo.Environment[CipherKey], Is.EqualTo("0123456789abcdef"));
            Assert.That(startInfo.Environment["ASPNETCORE_URLS"], Is.EqualTo("https://0.0.0.0:7125"));
            Assert.That(Environment.GetEnvironmentVariable(WebServer.ConnectionStringVariable), Is.Null, "only for the web server, not for the other programs LiveView starts");
        }

        [Test]
        public void TheKeyOfTheLoginsIsRandomWhenItIsNotSet()
        {
            Environment.SetEnvironmentVariable(JwtSigningKey, null);

            var first = WebServer.CreateStartInfo(@"C:\LiveView\WebApi", ConnectionString).Environment[JwtSigningKey];
            var second = WebServer.CreateStartInfo(@"C:\LiveView\WebApi", ConnectionString).Environment[JwtSigningKey];

            Assert.That(first, Has.Length.GreaterThanOrEqualTo(32));
            Assert.That(second, Is.Not.EqualTo(first));
        }

        [Test]
        public void TheConfiguredKeyOfTheLoginsIsKept()
        {
            Environment.SetEnvironmentVariable(JwtSigningKey, "configured-key-of-at-least-32-bytes");

            Assert.That(WebServer.CreateStartInfo(@"C:\LiveView\WebApi", ConnectionString).Environment[JwtSigningKey], Is.EqualTo("configured-key-of-at-least-32-bytes"));
        }

        [Test]
        public void TheCertificateIsUsedAgainUntilItExpiresSoon()
        {
            var now = DateTimeOffset.UtcNow;
            using var older = Load(WebServerCertificate.CreatePfx(now.AddDays(-100)));
            using var newer = Load(WebServerCertificate.CreatePfx(now));
            using var another = CreateAnotherCertificate(now);
            var certificates = new X509Certificate2Collection { another, older, newer };

            Assert.That(newer.NotAfter - newer.NotBefore, Is.LessThanOrEqualTo(TimeSpan.FromDays(825)), "iOS does not accept a longer one");
            Assert.That(WebServerCertificate.Find(certificates, now.LocalDateTime)?.Thumbprint, Is.EqualTo(newer.Thumbprint));
            Assert.That(WebServerCertificate.Find(certificates, newer.NotAfter.AddDays(-29)), Is.Null, "it expires soon");
            Assert.That(WebServerCertificate.Find(new X509Certificate2Collection { another }, now.LocalDateTime), Is.Null, "not made by LiveView");
        }

        private static X509Certificate2 Load(byte[] pfx) => X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.EphemeralKeySet);

        private static X509Certificate2 CreateAnotherCertificate(DateTimeOffset now)
        {
            using var rsa = RSA.Create(2048);
            return new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(now.AddDays(-1), now.AddYears(5));
        }
    }
}
