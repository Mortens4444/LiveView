using LiveView.Recording;
using NUnit.Framework;
using System;
using System.IO;

namespace LiveView.Recorder.Tests
{
    [TestFixture]
    public class RecorderEndpointTests
    {
        [Test]
        public void TheConnectionUrlHoldsEverythingTheClientNeeds()
        {
            var endpoint = new RecorderEndpoint { MachineName = "NAS", Address = "nas.example", Port = 4446, AccessKey = "a-B_c", CertificateHash = "0123ABCD" };

            var url = endpoint.ToConnectionUrl();

            Assert.That(url, Is.EqualTo("https://liveview:a-B_c@nas.example:4446/?sha256=0123ABCD"));
            Assert.That(RecorderEndpoint.TryParseConnectionUrl(url, out var parsed), Is.True);
            Assert.That(parsed.BaseUrl, Is.EqualTo("https://nas.example:4446/"));
            Assert.That(parsed.AccessKey, Is.EqualTo("a-B_c"));
            Assert.That(parsed.CertificateHash, Is.EqualTo("0123ABCD"));
        }

        [Test]
        public void AnIpv6AddressIsWrittenInBrackets()
        {
            var endpoint = new RecorderEndpoint { Address = "fd00::5", Port = 4445, AccessKey = "key", CertificateHash = "AB" };

            Assert.That(endpoint.BaseUrl, Is.EqualTo("https://[fd00::5]:4445/"));
            Assert.That(RecorderEndpoint.TryParseConnectionUrl(endpoint.ToConnectionUrl(), out var parsed), Is.True);
            Assert.That(parsed.Port, Is.EqualTo(4445));
        }

        [TestCase("https://liveview:key@host:443/?sha256=AB", 443)]
        [TestCase("https://liveview:key@host:443?sha256=AB", 443)]
        [TestCase("https://liveview:key@[fd00::5]:443/?sha256=AB", 443)]
        [TestCase("https://liveview:key@host/?sha256=AB", 4445)]
        [TestCase("https://liveview:key@[fd00::5]/?sha256=AB", 4445)]
        [TestCase("https://liveview:key@host:8443/?sha256=AB", 8443)]
        public void ThePortIsTheWrittenOneOrTheDefaultOfTheRecorder(string url, int port)
        {
            Assert.That(RecorderEndpoint.TryParseConnectionUrl(url, out var parsed), Is.True);
            Assert.That(parsed.Port, Is.EqualTo(port));
        }

        [Test]
        public void TheCertificateHashMayBeWrittenWithColonsAndLowercase()
        {
            Assert.That(RecorderEndpoint.TryParseConnectionUrl("https://liveview:key@host:4445/?sha256=ab:cd:ef", out var parsed), Is.True);
            Assert.That(parsed.CertificateHash, Is.EqualTo("ABCDEF"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("http://liveview:key@host:4445/?sha256=AB")]
        [TestCase("https://host:4445/?sha256=AB")]
        [TestCase("https://liveview:key@host:4445/")]
        [TestCase("not a url")]
        public void AnythingElseIsNotAConnectionUrl(string url)
        {
            Assert.That(RecorderEndpoint.TryParseConnectionUrl(url, out var parsed), Is.False);
            Assert.That(parsed, Is.Null);
        }

        [Test]
        public void TheRegistrationFileIsReadBack()
        {
            var file = Path.Combine(Path.GetTempPath(), "LiveViewRegistrationTests", Guid.NewGuid().ToString("N"), "registration.json");
            try
            {
                var lastSeen = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
                RecorderRegistrationFile.Write(new RecorderEndpoint { MachineName = "PC", Address = "pc.example", Port = 4445, AccessKey = "key", CertificateHash = "AB", LastSeenUtc = lastSeen }, file);

                var read = RecorderRegistrationFile.Read(file);

                Assert.That(read.BaseUrl, Is.EqualTo("https://pc.example:4445/"));
                Assert.That(read.AccessKey, Is.EqualTo("key"));
                Assert.That(read.LastSeenUtc, Is.EqualTo(lastSeen));
                Assert.That(File.ReadAllText(file), Does.Contain("\"ConnectionUrl\": \"https://liveview:key@pc.example:4445/?sha256=AB\""));
                Assert.That(RecorderRegistrationFile.Read(file + ".missing"), Is.Null);
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(file), true);
            }
        }
    }
}
