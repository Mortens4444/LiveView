#if ANDROID
using Android.Net.Http;
using Android.Webkit;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using System.Security.Cryptography;

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// Asks what to do with a server whose certificate Android does not trust, instead of refusing it.
    /// </summary>
    internal sealed class PinnedCertificateWebViewClient : MauiWebViewClient
    {
        private readonly Func<string, Task<bool>> isTrusted;

        /// <param name="isTrusted">Gets the SHA-256 fingerprint of the certificate.</param>
        public PinnedCertificateWebViewClient(WebViewHandler handler, Func<string, Task<bool>> isTrusted) : base(handler)
        {
            this.isTrusted = isTrusted;
        }

        public override async void OnReceivedSslError(Android.Webkit.WebView? view, SslErrorHandler? handler, SslError? error)
        {
            var trusted = false;
            try
            {
                var certificate = error?.Certificate == null ? null : SslCertificate.SaveState(error.Certificate)?.GetByteArray("x509-certificate");
                trusted = certificate != null && await isTrusted(Convert.ToHexString(SHA256.HashData(certificate)));
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"The certificate of the server cannot be checked: {ex}");
            }

            if (trusted)
            {
                handler?.Proceed();
            }
            else
            {
                handler?.Cancel();
            }
        }
    }
}
#endif
