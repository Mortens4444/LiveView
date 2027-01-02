using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace LiveView.Recording
{
    /// <summary>
    /// Sends a command URL to a camera with a GET request (e.g. go to a PTZ preset), see <see cref="PresetTracker"/>; an onvif:// one with <see cref="OnvifPtz"/>.
    /// Credentials in the URL (http://user:password@host/...) are sent as basic authentication.
    /// </summary>
    public static class CameraCommandSender
    {
        public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

        private static readonly HttpClient Client = new HttpClient { Timeout = Timeout };

        /// <summary>Returns null when the camera accepted the command, otherwise the reason (without the URL, it may hold a password).</summary>
        public static async Task<string> SendAsync(string url)
        {
            if (OnvifPtz.IsCommand(url))
            {
                return await OnvifPtz.SendAsync(url, Timeout).ConfigureAwait(false);
            }

            if (String.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return "The command is not an HTTP(S) URL.";
            }

            try
            {
                using (var request = new HttpRequestMessage(HttpMethod.Get, new UriBuilder(uri) { UserName = String.Empty, Password = String.Empty }.Uri))
                {
                    if (!String.IsNullOrEmpty(uri.UserInfo))
                    {
                        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(Uri.UnescapeDataString(uri.UserInfo))));
                    }

                    using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false))
                    {
                        return response.IsSuccessStatusCode ? null : $"The camera answered: {(int)response.StatusCode} {response.ReasonPhrase}.";
                    }
                }
            }
            catch (Exception ex) when (ex.GetBaseException() is OperationCanceledException || ex.GetBaseException() is HttpRequestException
                || ex.GetBaseException() is SocketException || ex.GetBaseException() is IOException)
            {
                return $"The camera did not answer ({ex.GetBaseException().Message}).";
            }
        }
    }
}
