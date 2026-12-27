using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace LiveView.WebApi.Services
{
    /// <summary>
    /// The HTTPS certificate of the web server when LiveView starts it: the development certificate of .NET needs the SDK, it is not on every computer.
    /// Self-signed, kept in the personal certificate store of the user, so a phone that accepted it does not warn again after a restart.
    /// </summary>
    public static class WebServerCertificate
    {
        private const string Organization = "Sziltech LiveView web server";

        /// <summary>iOS does not accept a server certificate that is valid for more than 825 days.</summary>
        private const int ValidDays = 800;

        private static readonly TimeSpan RenewBeforeExpiration = TimeSpan.FromDays(30);

        public static X509Certificate2 GetOrCreate()
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadWrite);
            var certificate = Find(store.Certificates, DateTime.Now);
            if (certificate == null)
            {
                // The key is stored with the certificate: Windows cannot use a key that is only in the memory for the server side of TLS.
                certificate = X509CertificateLoader.LoadPkcs12(CreatePfx(DateTimeOffset.UtcNow), null, X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet);
                store.Add(certificate);
            }

            return certificate;
        }

        /// <summary>The certificate made earlier that is valid the longest, null when there is none or it expires soon.</summary>
        public static X509Certificate2? Find(X509Certificate2Collection certificates, DateTime now)
        {
            return certificates
                .Where(certificate => certificate.SubjectName.Name == SubjectName.Name && certificate.HasPrivateKey
                    && certificate.NotBefore <= now && certificate.NotAfter > now + RenewBeforeExpiration)
                .OrderByDescending(certificate => certificate.NotAfter)
                .FirstOrDefault();
        }

        public static byte[] CreatePfx(DateTimeOffset now)
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest(SubjectName, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName(Environment.MachineName);
            names.AddDnsName("localhost");
            request.CertificateExtensions.Add(names.Build());
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
            using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(ValidDays - 1));
            return certificate.Export(X509ContentType.Pfx);
        }

        private static X500DistinguishedName SubjectName => new X500DistinguishedName($"CN={Environment.MachineName}, O={Organization}");
    }
}
