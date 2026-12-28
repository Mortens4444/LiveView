using Database.Models;
using Database.Services.PasswordHashers;
using System;
using System.Text.RegularExpressions;

namespace Database.Services
{
    /// <summary>
    /// The stream URL and the custom commands of a camera may hold {username}, {password} and {ip_address} instead of the ones of the camera
    /// (e.g. rtsp://{username}:{password}@{ip_address}/stream or http://{ip_address}/ptz.cgi?user={username}&amp;pwd={password}).
    /// The URL is stored and shown with the placeholders; only the code that connects to the camera may call <see cref="Resolve"/>, and it must not show or log the result.
    /// The one exception is the QR code of the camera properties, when the user asks for the credentials in it.
    /// </summary>
    public static class CameraUrl
    {
        public const string UsernamePlaceholder = "{username}";
        public const string PasswordPlaceholder = "{password}";
        public const string IpAddressPlaceholder = "{ip_address}";

        /// <summary>
        /// The URL with the IP address, the username and the password of the camera; the credentials are escaped (an '@' or '&amp;' in the password
        /// does not break the URL). The username and the password are added to a stream URL of the camera that has no login data, otherwise a camera that is
        /// asked for its picture without them refuses it. Any other URL without placeholders is returned as it is.
        /// </summary>
        public static string Resolve(string url, Camera camera)
        {
            if (String.IsNullOrEmpty(url) || camera == null)
            {
                return url;
            }

            if (String.Equals(url, camera.StreamUrl, StringComparison.Ordinal) && !String.IsNullOrEmpty(camera.EncryptedUsername) && !HasLoginData(url))
            {
                url = url.Insert(url.IndexOf("://", StringComparison.Ordinal) + 3, $"{UsernamePlaceholder}:{PasswordPlaceholder}@");
            }

            // The braces of the credentials are escaped too, so a username cannot bring in a placeholder.
            url = ReplaceCredential(url, UsernamePlaceholder, camera.EncryptedUsername, CameraPasswordCryptor.UsernameDecrypt);
            url = ReplaceCredential(url, PasswordPlaceholder, camera.EncryptedPassword, CameraPasswordCryptor.PasswordDecrypt);
            return GetDisplayText(url, camera);
        }

        /// <summary>The URL to show on the camera picture: with the IP address (it tells the cameras apart), but with the placeholders of the credentials.</summary>
        public static string GetDisplayText(string url, Camera camera)
        {
            return String.IsNullOrEmpty(url) || camera == null
                ? url
                : url.Replace(IpAddressPlaceholder, camera.IpAddress?.Trim() ?? String.Empty, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Whether <see cref="Resolve"/> would put the username or the password of the camera into the URL.</summary>
        public static bool HasCredentialPlaceholder(string url)
        {
            return url != null && (url.Contains(UsernamePlaceholder, StringComparison.OrdinalIgnoreCase) || url.Contains(PasswordPlaceholder, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Whether the URL holds a username or a password (or their placeholder), or it is not a URL that can hold them (e.g. a video source).</summary>
        private static bool HasLoginData(string url)
        {
            return !Regex.IsMatch(url, "^(https?|rtsp)://[^/?#@]+([/?#]|$)", RegexOptions.IgnoreCase)
                || HasCredentialPlaceholder(url)
                || Regex.IsMatch(url, "[?&](user|usr|username|login|loginuse|pwd|pass|passwd|password|loginpas)=", RegexOptions.IgnoreCase);
        }

        private static string ReplaceCredential(string url, string placeholder, string encryptedValue, Func<string, string> decrypt)
        {
            if (url.IndexOf(placeholder, StringComparison.OrdinalIgnoreCase) < 0)
            {
                return url;
            }

            var value = String.IsNullOrEmpty(encryptedValue) ? String.Empty : decrypt(encryptedValue);
            return url.Replace(placeholder, Uri.EscapeDataString(value ?? String.Empty), StringComparison.OrdinalIgnoreCase);
        }
    }
}
