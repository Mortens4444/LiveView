using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Text;

namespace LiveView.Recording
{
    /// <summary>The HTTP client of the recorder service for LiveView: it accepts only the certificate of the recorder and authenticates with its access key.</summary>
    public static class RecorderHttpClient
    {
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

        public static HttpClient Create(RecorderEndpoint endpoint, TimeSpan? timeout = null)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException(nameof(endpoint));
            }

            var handler = new SocketsHttpHandler
            {
                SslOptions = new SslClientAuthenticationOptions
                {
                    // Every connection shows the certificate again: a resumed session would skip the pinning.
                    AllowTlsResume = false,
                    RemoteCertificateValidationCallback = (sender, certificate, chain, errors) =>
                        certificate != null && String.Equals(CameraStreamServer.GetCertificateHash(certificate), endpoint.CertificateHash, StringComparison.OrdinalIgnoreCase)
                }
            };
            var client = new HttpClient(handler, true) { Timeout = timeout ?? DefaultTimeout };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{CameraStreamServer.UserName}:{endpoint.AccessKey}")));
            return client;
        }
    }
}
