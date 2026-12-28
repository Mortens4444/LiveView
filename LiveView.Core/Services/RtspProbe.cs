using LiveView.Core.Enums;
using System;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LiveView.Core.Services
{
    /// <summary>Asks a camera whether it has an RTSP stream (DESCRIBE), with basic or digest authentication when the camera needs it.</summary>
    internal static class RtspProbe
    {
        private const int DefaultPort = 554;
        private const int MaxAnswerLength = 64 * 1024;

        public static CameraUrlAnswer Probe(Uri uri, int timeoutMs)
        {
            using (var client = new TcpClient())
            {
                if (!client.ConnectAsync(uri.Host, uri.Port > 0 ? uri.Port : DefaultPort).Wait(timeoutMs))
                {
                    return CameraUrlAnswer.NoAnswer;
                }

                client.SendTimeout = timeoutMs;
                client.ReceiveTimeout = timeoutMs;
                var stream = client.GetStream();

                // The camera gets the credentials only in the Authorization header.
                var address = uri.GetComponents(UriComponents.AbsoluteUri & ~UriComponents.UserInfo, UriFormat.UriEscaped);
                var answer = Describe(stream, address, 1, null);
                if (GetStatus(answer) == 401 && uri.UserInfo.Length > 0)
                {
                    answer = Describe(stream, address, 2, CreateAuthorization(answer, address, Uri.UnescapeDataString(uri.UserInfo)));
                }

                switch (GetStatus(answer))
                {
                    case 200:
                        return CameraUrlAnswer.Stream;
                    case 401:
                    case 403:
                        return CameraUrlAnswer.Unauthorized;
                    case 404:
                        return CameraUrlAnswer.NotFound;
                    case null:
                        return CameraUrlAnswer.NoAnswer;
                    default:
                        return CameraUrlAnswer.NoPicture;
                }
            }
        }

        private static string Describe(NetworkStream stream, string address, int sequenceNumber, string authorization)
        {
            var request = $"DESCRIBE {address} RTSP/1.0\r\nCSeq: {sequenceNumber}\r\nUser-Agent: LiveView\r\nAccept: application/sdp\r\n{authorization}\r\n";
            var bytes = Encoding.ASCII.GetBytes(request);
            stream.Write(bytes, 0, bytes.Length);

            var answer = new StringBuilder();
            var buffer = new byte[4096];
            int length;
            while (answer.Length < MaxAnswerLength && (length = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                answer.Append(Encoding.ASCII.GetString(buffer, 0, length));
                if (answer.ToString().Contains("\r\n\r\n"))
                {
                    break;
                }
            }
            return answer.ToString();
        }

        private static int? GetStatus(string answer)
        {
            var match = Regex.Match(answer, @"^RTSP/1\.\d (\d{3})");
            return match.Success ? Int32.Parse(match.Groups[1].Value) : (int?)null;
        }

        /// <param name="credentials">user:password</param>
        private static string CreateAuthorization(string answer, string address, string credentials)
        {
            var challenge = Regex.Match(answer, @"^WWW-Authenticate:\s*Digest (.*?)\r?$", RegexOptions.IgnoreCase | RegexOptions.Multiline);
            if (!challenge.Success)
            {
                return $"Authorization: Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials))}\r\n";
            }

            var realm = GetValue(challenge.Groups[1].Value, "realm");
            var nonce = GetValue(challenge.Groups[1].Value, "nonce");
            var userInfo = credentials.Split(new[] { ':' }, 2);
            var secret = GetHash($"{userInfo[0]}:{realm}:{userInfo.ElementAtOrDefault(1)}");
            var response = GetHash($"{secret}:{nonce}:{GetHash($"DESCRIBE:{address}")}");
            return $"Authorization: Digest username=\"{userInfo[0]}\", realm=\"{realm}\", nonce=\"{nonce}\", uri=\"{address}\", response=\"{response}\"\r\n";
        }

        private static string GetValue(string challenge, string name)
        {
            return Regex.Match(challenge, name + "=\"([^\"]*)\"", RegexOptions.IgnoreCase).Groups[1].Value;
        }

        /// <summary>MD5: the digest authentication of RTSP uses it.</summary>
        private static string GetHash(string text)
        {
            using (var md5 = MD5.Create())
            {
                return BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", String.Empty).ToLowerInvariant();
            }
        }
    }
}
