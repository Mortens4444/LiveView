using LiveView.Core.Enums;
using LiveView.Recording;
using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;

namespace LiveView.Core.Services
{
    public static class UriCaller
    {
        /// <summary>Tries whether the URL is the picture of a camera. The user name and the password are the ones in the URL.</summary>
        public static CameraUrlAnswer Probe(string url, int timeoutMs)
        {
            if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri))
            {
                return CameraUrlAnswer.NoPicture;
            }

            try
            {
                switch (uri.Scheme)
                {
                    case "rtsp":
                        return RtspProbe.Probe(uri, timeoutMs);
                    case "mms":
                        using (var client = new TcpClient())
                        {
                            return client.ConnectAsync(uri.Host, uri.Port > 0 ? uri.Port : 1755).Wait(timeoutMs) ? CameraUrlAnswer.Stream : CameraUrlAnswer.NoAnswer;
                        }
                    case "http":
                    case "https":
                        return ProbeHttp(uri, timeoutMs);
                    default:
                        return CameraUrlAnswer.NoPicture;
                }
            }
            catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.ResponseEnded || ex.HttpRequestError == HttpRequestError.InvalidResponse)
            {
                // The camera is there, but it closes the connection or answers something else for this URL.
                return CameraUrlAnswer.NoPicture;
            }
            catch (Exception ex) when (IsExpectedNetworkFailure(ex))
            {
                return CameraUrlAnswer.NoAnswer;
            }
        }

        /// <summary>
        /// With GET: there are cameras that close the connection when they get HEAD. The credentials are sent only when the camera asks for them, in the way
        /// it asks (basic or digest): many cameras lock themselves after some refused logins.
        /// </summary>
        private static CameraUrlAnswer ProbeHttp(Uri uri, int timeoutMs)
        {
            using (var handler = new HttpClientHandler())
            {
                var userInfo = Uri.UnescapeDataString(uri.UserInfo).Split(new[] { ':' }, 2);
                if (userInfo.Length == 2)
                {
                    handler.Credentials = new NetworkCredential(userInfo[0], userInfo[1]);
                }

                using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromMilliseconds(timeoutMs) })
                using (var response = client.GetAsync(RemoveCredentials(uri), HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                {
                    if (response.StatusCode == HttpStatusCode.NotFound)
                    {
                        return CameraUrlAnswer.NotFound;
                    }

                    if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                    {
                        return CameraUrlAnswer.Unauthorized;
                    }

                    return response.IsSuccessStatusCode ? GetAnswer(response.Content.Headers.ContentType?.MediaType) : CameraUrlAnswer.NoPicture;
                }
            }
        }

        private static CameraUrlAnswer GetAnswer(string mediaType)
        {
            mediaType = mediaType?.ToLowerInvariant() ?? String.Empty;
            if (mediaType.StartsWith("multipart/", StringComparison.Ordinal))
            {
                return CameraUrlAnswer.Mjpeg;
            }

            if (mediaType.StartsWith("image/", StringComparison.Ordinal))
            {
                return CameraUrlAnswer.Image;
            }

            // Many cameras answer every unknown URL with a page (e.g. the login page).
            return mediaType.StartsWith("text/", StringComparison.Ordinal) || mediaType.EndsWith("json", StringComparison.Ordinal)
                || mediaType.EndsWith("xml", StringComparison.Ordinal) || mediaType.EndsWith("javascript", StringComparison.Ordinal)
                ? CameraUrlAnswer.NoPicture
                : CameraUrlAnswer.Stream;
        }

        /// <summary>The text the camera answers, null when it refuses the request or does not answer.</summary>
        public static string GetText(string url, int timeoutMs)
        {
            if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri))
            {
                return null;
            }

            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(timeoutMs), MaxResponseContentBufferSize = 1024 * 1024 })
                using (var request = CreateGetRequest(uri))
                using (var response = client.SendAsync(request).GetAwaiter().GetResult())
                {
                    return response.IsSuccessStatusCode ? response.Content.ReadAsStringAsync().GetAwaiter().GetResult() : null;
                }
            }
            catch (Exception ex) when (IsExpectedNetworkFailure(ex))
            {
                return null;
            }
        }

        private static Uri RemoveCredentials(Uri uri)
        {
            return new UriBuilder(uri) { UserName = String.Empty, Password = String.Empty }.Uri;
        }

        /// <summary>The credentials of the URL (http://user:password@host/...) are sent as basic authentication.</summary>
        private static HttpRequestMessage CreateGetRequest(Uri uri)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, RemoveCredentials(uri));
            if (!String.IsNullOrEmpty(uri.UserInfo))
            {
                var credentials = Uri.UnescapeDataString(uri.UserInfo);
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));
            }
            return request;
        }

        /// <summary>
        /// Sends a camera command (e.g. go to a PTZ preset: http://camera/decoder_control.cgi?command=31&amp;user=...&amp;pwd=...) with a GET request,
        /// unlike <see cref="Probe"/>, which only looks for a picture. Credentials in the URL (http://user:password@host/...) are sent as basic authentication.
        /// A command of an ONVIF camera (onvif://...) is sent with <see cref="OnvifPtz"/>.
        /// Returns null when the camera accepted it, otherwise the reason (without the URL, it may hold a password).
        /// </summary>
        public static string SendCommand(string url, int timeoutMs = 5000)
        {
            if (OnvifPtz.IsCommand(url))
            {
                return OnvifPtz.SendAsync(url, TimeSpan.FromMilliseconds(timeoutMs)).GetAwaiter().GetResult();
            }

            if (String.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return "The command is not an HTTP(S) URL.";
            }

            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(timeoutMs) })
                using (var request = CreateGetRequest(uri))
                using (var response = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                {
                    return response.IsSuccessStatusCode ? null : $"The camera answered: {(int)response.StatusCode} {response.ReasonPhrase}.";
                }
            }
            catch (Exception ex) when (IsExpectedNetworkFailure(ex))
            {
                return $"The camera did not answer ({ex.GetBaseException().Message}).";
            }
        }

        private static bool IsExpectedNetworkFailure(Exception ex)
        {
            var baseException = ex.GetBaseException();
            return baseException is OperationCanceledException
                || baseException is HttpRequestException
                || baseException is SocketException
                || baseException is IOException;
        }
    }
}
