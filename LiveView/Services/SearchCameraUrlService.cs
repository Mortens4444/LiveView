using Database.Services;
using LiveView.Core.Enums;
using LiveView.Core.Services;
using LiveView.Dto;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace LiveView.Services
{
    public class SearchCameraUrlService
    {
        private readonly Dictionary<string, List<string>> cameraUrls = new Dictionary<string, List<string>>();
        private const string TargetNamespace = "LiveView.Resources.CameraUrls.";

        /// <summary>A camera that does not answer this many times one after the other is not asked again on that port.</summary>
        private const int MaxNoAnswer = 3;

        public SearchCameraUrlService()
        {
            InitializeCameraUrls();
        }

        public static List<string> GetManufacturers()
        {
            return GetResources().Select(GetManufacturer).ToList();
        }

        public List<string> GetCameraUrls(string manufacturer)
        {
            // The MJPEG streams before the ASF ones of the same camera: the MortoGraphy mode cannot show ASF.
            return cameraUrls[manufacturer].OrderBy(IsAsf).ToList();
        }

        private static bool IsAsf(string url)
        {
            return url.Contains(".asf");
        }

        public List<string> GetAllCameraUrls()
        {
            return cameraUrls
                .SelectMany(c => c.Value)
                .Distinct()
                .OrderBy(IsAsf)
                .ThenBy(url => url)
                .ToList();
        }

        /// <summary>
        /// Tries the URLs from <paramref name="startIndex"/> (and the ones before it at the end) until it finds a video. A still picture is the result only when there is no video.
        /// </summary>
        /// <param name="progress">Called with the number of the tried URLs and the index of the next one.</param>
        /// <returns>The index of the URL (-1: not found) and the best answer of the camera.</returns>
        public static (int Index, CameraUrlAnswer Answer) Find(NetCamera camera, IReadOnlyList<string> cameraUrls, int startIndex, int timeoutMs, Action<int, int> progress = null)
        {
            var index = -1;
            var best = CameraUrlAnswer.NoAnswer;
            var noAnswers = new Dictionary<string, int>();
            var logins = new RefusedLogins();

            for (var i = 0; i < cameraUrls.Count && best < CameraUrlAnswer.Stream && !logins.IsLockNear; i++)
            {
                var actual = (Math.Max(startIndex, 0) + i) % cameraUrls.Count;
                progress?.Invoke(i, actual);

                var server = Uri.TryCreate(ModifyUrl(camera, cameraUrls[actual]), UriKind.Absolute, out var uri) ? $"{uri.Scheme}://{uri.Authority}" : String.Empty;
                noAnswers.TryGetValue(server, out var noAnswer);
                if (noAnswer >= MaxNoAnswer)
                {
                    continue;
                }

                var answer = Probe(camera, cameraUrls[actual], timeoutMs, logins);
                noAnswers[server] = answer == CameraUrlAnswer.NoAnswer ? noAnswer + 1 : 0;
                if (answer > best)
                {
                    best = answer;
                    index = answer >= CameraUrlAnswer.Image ? actual : -1;
                }
            }

            return (index, best);
        }

        private static CameraUrlAnswer Probe(NetCamera camera, string url, int timeoutMs, RefusedLogins logins)
        {
            var parameters = LoginParameter.Matches(url);
            if (parameters.Count > 0)
            {
                // The URL sends the password at once: first without it, to send it only to the URLs the camera has.
                var answer = UriCaller.Probe(ModifyUrl(camera, LoginParameter.Replace(url, String.Empty)), timeoutMs);
                if (answer != CameraUrlAnswer.Unauthorized && answer != CameraUrlAnswer.NoPicture)
                {
                    return answer;
                }
            }
            else if (!url.Contains("[USERNAME]") && !url.Contains("[PASSWORD]"))
            {
                return UriCaller.Probe(ModifyUrl(camera, url), timeoutMs);
            }

            var way = String.Join("&", parameters.Cast<Match>().Select(parameter => parameter.Groups[1].Value));
            if (logins.IsRefused(way))
            {
                return CameraUrlAnswer.Unauthorized;
            }

            var result = UriCaller.Probe(ModifyUrl(camera, url), timeoutMs);
            logins.Add(way, result);
            return result;
        }

        /// <summary>A parameter of the URL with the user name or the password, e.g. user=[USERNAME]&amp;</summary>
        private static readonly Regex LoginParameter = new Regex(@"(?<=[?&])([^?&=]+)=\[(?:USERNAME|PASSWORD)\](?:&|$)");

        /// <summary>
        /// Many cameras lock themselves after some refused logins (then they do not even answer), so a way of login (the names of the parameters) that was refused is not tried on and on.
        /// </summary>
        private sealed class RefusedLogins
        {
            private const int MaxOfOneWay = 2;
            private const int MaxOfAll = 6;

            private readonly Dictionary<string, int> refused = new Dictionary<string, int>();

            public bool IsLockNear => refused.Values.Sum() >= MaxOfAll;

            public bool IsRefused(string way)
            {
                return refused.TryGetValue(way, out var count) && count >= MaxOfOneWay;
            }

            public void Add(string way, CameraUrlAnswer answer)
            {
                if (answer == CameraUrlAnswer.Unauthorized)
                {
                    refused.TryGetValue(way, out var count);
                    refused[way] = count + 1;
                }
            }
        }

        /// <summary>The URL with the data of the camera, to connect to it. It may hold the password: it must not be shown or logged.</summary>
        public static string ModifyUrl(NetCamera camera, string url)
        {
            return ReplaceTokens(camera, url, Uri.EscapeDataString(camera?.Username ?? String.Empty), Uri.EscapeDataString(camera?.Password ?? String.Empty), camera?.IpAddress?.Trim());
        }

        /// <summary>The URL as the camera properties store it: with the placeholders of <see cref="CameraUrl"/>.</summary>
        public static string GetStreamUrl(NetCamera camera, string url)
        {
            return ReplaceTokens(camera, url, CameraUrl.UsernamePlaceholder, CameraUrl.PasswordPlaceholder, CameraUrl.IpAddressPlaceholder);
        }

        private static string ReplaceTokens(NetCamera camera, string url, string username, string password, string ipAddress)
        {
            if (String.IsNullOrEmpty(camera?.Username) && String.IsNullOrEmpty(camera?.Password))
            {
                url = url.Replace("[USERNAME]:[PASSWORD]@", String.Empty);
            }

            return url.Trim()
                .Replace("[USERNAME]", username)
                .Replace("[PASSWORD]", password)
                .Replace("[IP_ADDRESS]", ipAddress)
                .Replace("[CHANNEL]", camera?.Channel.ToString())
                .Replace("[WIDTH]", camera?.Width.ToString())
                .Replace("[HEIGHT]", camera?.Height.ToString());
        }

        private void InitializeCameraUrls()
        {
            foreach (var resource in GetResources())
            {
                cameraUrls[GetManufacturer(resource)] = ResourceHelper.ReadEmbeddedResourceByLines(resource).ToList();
            }
        }

        private static IEnumerable<string> GetResources()
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceNames()
                .Where(name => name.StartsWith(TargetNamespace))
                .OrderBy(name => name);
        }

        private static string GetManufacturer(string resource)
        {
            return Path.GetFileNameWithoutExtension(resource).Replace(TargetNamespace, String.Empty);
        }
    }
}
