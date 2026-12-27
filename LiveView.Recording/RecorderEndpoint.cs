using System;
using System.Globalization;
using System.Net;

namespace LiveView.Recording
{
    /// <summary>
    /// Where and how the camera windows reach the recorder service. The recorder publishes it in its registration file (<see cref="RecorderRegistrationFile"/>);
    /// LiveView on another computer gets it as one URL (<see cref="ToConnectionUrl"/>): https://liveview:access key@address:port/?sha256=certificate hash.
    /// </summary>
    public sealed class RecorderEndpoint
    {
        private const string CertificateHashParameter = "sha256";

        public string MachineName { get; set; }

        /// <summary>Host name or IP address.</summary>
        public string Address { get; set; }

        public int Port { get; set; }

        /// <summary>SHA-256 hash of the TLS certificate of the recorder, the only certificate the clients accept.</summary>
        public string CertificateHash { get; set; }

        /// <summary>The password of <see cref="CameraStreamServer.UserName"/>.</summary>
        public string AccessKey { get; set; }

        public DateTime LastSeenUtc { get; set; }

        public string BaseUrl => $"https://{FormatHost(Address)}:{Port}/";

        /// <summary>Everything a client needs in one line, to be set in LiveView on another computer.</summary>
        public string ToConnectionUrl()
        {
            return $"https://{CameraStreamServer.UserName}:{Uri.EscapeDataString(AccessKey ?? String.Empty)}@{FormatHost(Address)}:{Port}/?{CertificateHashParameter}={CertificateHash}";
        }

        /// <summary>Reads a URL made by <see cref="ToConnectionUrl"/>. False when it is not one (e.g. it has no access key or certificate hash).</summary>
        public static bool TryParseConnectionUrl(string url, out RecorderEndpoint endpoint)
        {
            endpoint = null;
            if (String.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                return false;
            }

            var userInfo = uri.UserInfo.Split(new[] { ':' }, 2);
            if (userInfo.Length != 2 || userInfo[1].Length == 0)
            {
                return false;
            }

            string certificateHash = null;
            foreach (var parameter in uri.Query.TrimStart('?').Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = parameter.Split(new[] { '=' }, 2);
                if (parts.Length == 2 && String.Equals(parts[0], CertificateHashParameter, StringComparison.OrdinalIgnoreCase))
                {
                    certificateHash = Uri.UnescapeDataString(parts[1]).Replace(":", String.Empty).ToUpperInvariant();
                }
            }

            if (String.IsNullOrEmpty(certificateHash))
            {
                return false;
            }

            endpoint = new RecorderEndpoint
            {
                MachineName = uri.Host,
                Address = uri.Host,
                Port = HasPort(uri) ? uri.Port : RecorderSettings.DefaultPort,
                CertificateHash = certificateHash,
                AccessKey = Uri.UnescapeDataString(userInfo[1]),
                LastSeenUtc = DateTime.UtcNow
            };
            return true;
        }

        public override string ToString()
        {
            return String.Format(CultureInfo.InvariantCulture, "{0} ({1}:{2})", MachineName, Address, Port);
        }

        /// <summary>Whether the port is written in the URL: <see cref="Uri.IsDefaultPort"/> is true for ":443" too.</summary>
        private static bool HasPort(Uri uri)
        {
            var start = uri.OriginalString.IndexOf("://", StringComparison.Ordinal) + 3;
            var end = uri.OriginalString.IndexOfAny(new[] { '/', '?', '#' }, start);
            var authority = end < 0 ? uri.OriginalString.Substring(start) : uri.OriginalString.Substring(start, end - start);
            var host = authority.Substring(authority.LastIndexOf('@') + 1);
            // An IPv6 address has colons too, but it ends with a bracket.
            return host.LastIndexOf(':') > host.LastIndexOf(']') && !host.EndsWith(":", StringComparison.Ordinal);
        }

        /// <summary>An IPv6 address is written in brackets in a URL.</summary>
        private static string FormatHost(string address)
        {
            return IPAddress.TryParse(address, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && !address.StartsWith("[", StringComparison.Ordinal)
                ? $"[{address}]"
                : address;
        }
    }
}
