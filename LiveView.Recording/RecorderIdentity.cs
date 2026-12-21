using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace LiveView.Recording
{
    /// <summary>
    /// The TLS certificate and the access key of the recorder service. Created at the first start and kept in a file, so the clients
    /// (which pin the certificate and know the key) keep working after a restart. On Windows the file is in the profile of the account the service runs as,
    /// protected with DPAPI for that account; on Linux only its owner can read it (mode 600).
    /// </summary>
    public sealed class RecorderIdentity : IDisposable
    {
        private RecorderIdentity(X509Certificate2 certificate, string accessKey)
        {
            Certificate = certificate;
            AccessKey = accessKey;
        }

        /// <summary>Self-signed, with its private key.</summary>
        public X509Certificate2 Certificate { get; }

        public string AccessKey { get; }

        public static RecorderIdentity LoadOrCreate(string filePath, ILogger logger)
        {
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            if (File.Exists(filePath))
            {
                try
                {
                    var stored = JsonSerializer.Deserialize<StoredIdentity>(Unprotect(File.ReadAllBytes(filePath)));
                    return new RecorderIdentity(LoadCertificate(Convert.FromBase64String(stored.Pfx)), stored.AccessKey);
                }
                catch (Exception ex) when (ex is CryptographicException || ex is JsonException || ex is FormatException || ex is ArgumentNullException)
                {
                    logger.LogWarning($"The identity of the recorder ({filePath}) cannot be read, a new certificate and access key are created: {ex.Message}");
                }
            }

            var pfx = CreateCertificate();
            var accessKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            Directory.CreateDirectory(Path.GetDirectoryName(filePath));
            var data = JsonSerializer.SerializeToUtf8Bytes(new StoredIdentity { Pfx = Convert.ToBase64String(pfx), AccessKey = accessKey });
            WriteProtected(filePath, data);
            var identity = new RecorderIdentity(LoadCertificate(pfx), accessKey);
            logger.LogInformation($"A new certificate ({CameraStreamServer.GetCertificateHash(identity.Certificate)}) and access key were created for the recorder.");
            return identity;
        }

        public void Dispose()
        {
            Certificate.Dispose();
        }

        private static byte[] Unprotect(byte[] data)
        {
            return OperatingSystem.IsWindows() ? ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser) : data;
        }

        /// <summary>Windows: DPAPI of the account. Elsewhere: a file only its owner can read and write, created so (never readable by others, not even for a moment).</summary>
        private static void WriteProtected(string filePath, byte[] data)
        {
            if (OperatingSystem.IsWindows())
            {
                File.WriteAllBytes(filePath, ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser));
                return;
            }

            var options = new FileStreamOptions
            {
                Mode = FileMode.Create,
                Access = FileAccess.Write,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            };
            using (var stream = new FileStream(filePath, options))
            {
                stream.Write(data, 0, data.Length);
            }

            File.SetUnixFileMode(filePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        /// <summary>RSA 2048, valid for 10 years, for the computer name and localhost.</summary>
        private static byte[] CreateCertificate()
        {
            using (var rsa = RSA.Create(2048))
            {
                var request = new CertificateRequest($"CN={Environment.MachineName}, O=Sziltech LiveView Recorder", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                var names = new SubjectAlternativeNameBuilder();
                names.AddDnsName(Environment.MachineName);
                names.AddDnsName("localhost");
                try
                {
                    var hostName = Dns.GetHostEntry(String.Empty).HostName;
                    if (!String.Equals(hostName, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
                    {
                        names.AddDnsName(hostName);
                    }
                }
                catch (System.Net.Sockets.SocketException)
                {
                    // Only the computer name.
                }

                request.CertificateExtensions.Add(names.Build());
                request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
                request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
                using (var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10)))
                {
                    return certificate.Export(X509ContentType.Pfx);
                }
            }
        }

        /// <summary>On Windows with a stored (not ephemeral) key: SChannel cannot use an ephemeral key for the server side of TLS.</summary>
        private static X509Certificate2 LoadCertificate(byte[] pfx)
        {
            return X509CertificateLoader.LoadPkcs12(pfx, null, OperatingSystem.IsWindows() ? X509KeyStorageFlags.UserKeySet : X509KeyStorageFlags.EphemeralKeySet);
        }

        private sealed class StoredIdentity
        {
            public string Pfx { get; set; }

            public string AccessKey { get; set; }
        }
    }
}
