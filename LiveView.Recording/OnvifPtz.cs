using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace LiveView.Recording
{
    /// <summary>
    /// Moves a camera that understands ONVIF. Its commands look like the command URLs of the other cameras: onvif://user:password@192.168.0.10:8000/ptz/left, where the end is
    /// left, right, up, down, up-left, up-right, down-left, down-right, zoom-in, zoom-out, stop, home, preset/1 (go to it) or save/1 (store the place as preset 1).
    /// </summary>
    public static class OnvifPtz
    {
        private const string Scheme = "onvif";
        private const string CommandPath = "/ptz/";
        private const int DefaultPort = 80;
        private const int MaxAnswerLength = 1024 * 1024;

        private static readonly XNamespace Soap = "http://www.w3.org/2003/05/soap-envelope";
        private static readonly XNamespace Device = "http://www.onvif.org/ver10/device/wsdl";
        private static readonly XNamespace Media = "http://www.onvif.org/ver10/media/wsdl";
        private static readonly XNamespace Ptz = "http://www.onvif.org/ver20/ptz/wsdl";
        private static readonly XNamespace Schema = "http://www.onvif.org/ver10/schema";
        private static readonly XNamespace Security = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";
        private static readonly XNamespace Utility = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd";
        private const string PasswordDigest = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-username-token-profile-1.0#PasswordDigest";

        /// <summary>A camera whose stop got lost on the network stops by itself after this. Not every camera knows it: the Arenti P2F turns to its end.</summary>
        private static readonly TimeSpan LongestMove = TimeSpan.FromSeconds(10);

        /// <summary>A camera that refused the login is not asked again for this long: many cameras lock themselves.</summary>
        private static readonly TimeSpan RefusedLoginPause = TimeSpan.FromMinutes(10);

        private static readonly Dictionary<string, (double Pan, double Tilt, double Zoom)> Moves = new Dictionary<string, (double Pan, double Tilt, double Zoom)>(StringComparer.OrdinalIgnoreCase)
        {
            ["left"] = (-1, 0, 0),
            ["right"] = (1, 0, 0),
            ["up"] = (0, 1, 0),
            ["down"] = (0, -1, 0),
            ["up-left"] = (-1, 1, 0),
            ["up-right"] = (1, 1, 0),
            ["down-left"] = (-1, -1, 0),
            ["down-right"] = (1, -1, 0),
            ["zoom-in"] = (0, 0, 1),
            ["zoom-out"] = (0, 0, -1)
        };

        private const double Speed = 0.5;

        /// <summary>Without cookies and redirections: the password goes only to the camera.</summary>
        private static readonly HttpClient Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = MaxAnswerLength
        };

        /// <summary>By the address and the login of the camera.</summary>
        private static readonly ConcurrentDictionary<string, Session> Sessions = new ConcurrentDictionary<string, Session>(StringComparer.Ordinal);

        public static bool IsCommand(string url)
        {
            return Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Scheme;
        }

        /// <summary>Whether a camera at this address (onvif://192.168.0.10:8000) can be moved with ONVIF. It is asked without a login.</summary>
        public static async Task<bool> IsSupportedAsync(string url, TimeSpan timeout)
        {
            if (!IsCommand(url))
            {
                return false;
            }

            using (var cancellation = new CancellationTokenSource(timeout))
            {
                try
                {
                    var services = await GetServicesAsync(new Uri(url.Trim()), cancellation.Token).ConfigureAwait(false);
                    return services.Ptz != null;
                }
                catch (Exception ex) when (IsExpected(ex))
                {
                    return false;
                }
            }
        }

        /// <summary>Returns null when the camera accepted the command, otherwise the reason (without the URL, it may hold a password).</summary>
        public static async Task<string> SendAsync(string url, TimeSpan timeout)
        {
            if (!IsCommand(url))
            {
                return "The command is not an ONVIF URL.";
            }

            var uri = new Uri(url.Trim());
            if (!uri.AbsolutePath.StartsWith(CommandPath, StringComparison.OrdinalIgnoreCase))
            {
                return "The ONVIF command is not known.";
            }

            var command = uri.AbsolutePath.Substring(CommandPath.Length).Trim('/').ToLowerInvariant();
            var session = Sessions.GetOrAdd($"{uri.UserInfo}@{uri.Host}:{uri.Port}", key => new Session(uri));
            using (var cancellation = new CancellationTokenSource(timeout))
            {
                try
                {
                    return await session.SendAsync(command, cancellation.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (IsExpected(ex))
                {
                    return $"The camera did not answer ({(ex is OperationCanceledException ? "timeout" : ex.GetBaseException().Message)}).";
                }
            }
        }

        private static bool IsExpected(Exception ex)
        {
            return ex is OperationCanceledException || ex is HttpRequestException || ex is IOException || ex is SocketException || ex is XmlException || ex is OnvifException;
        }

        private static async Task<(Uri Media, Uri Ptz)> GetServicesAsync(Uri camera, CancellationToken cancellationToken)
        {
            var answer = await AskAsync(GetAddress(camera, "/onvif/device_service"), null, new XElement(Device + "GetCapabilities", new XElement(Device + "Category", "All")), cancellationToken).ConfigureAwait(false);

            // Only the path is used: the address in the answer is wrong when the camera is behind a router.
            Uri GetService(string name)
            {
                var address = answer.Descendants(Schema + name).Elements(Schema + "XAddr").FirstOrDefault()?.Value;
                return Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri) ? GetAddress(camera, uri.PathAndQuery) : null;
            }

            return (GetService("Media"), GetService("PTZ"));
        }

        private static Uri GetAddress(Uri camera, string path)
        {
            return new Uri(new UriBuilder(Uri.UriSchemeHttp, camera.Host, camera.Port > 0 ? camera.Port : DefaultPort).Uri, path);
        }

        /// <param name="security">The login; null for the questions that need none.</param>
        private static async Task<XElement> AskAsync(Uri address, XElement security, XElement question, CancellationToken cancellationToken)
        {
            var envelope = new XElement(Soap + "Envelope", security == null ? null : new XElement(Soap + "Header", security), new XElement(Soap + "Body", question));
            using (var content = new StringContent("<?xml version=\"1.0\" encoding=\"utf-8\"?>" + envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8))
            {
                content.Headers.ContentType = new MediaTypeHeaderValue("application/soap+xml") { CharSet = "utf-8" };
                using (var response = await Client.PostAsync(address, content, cancellationToken).ConfigureAwait(false))
                {
                    var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    if (response.IsSuccessStatusCode || text.Contains("Fault", StringComparison.Ordinal))
                    {
                        using (var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                        {
                            var body = XElement.Load(reader).Element(Soap + "Body");
                            var fault = body?.Element(Soap + "Fault");
                            if (fault == null && body != null)
                            {
                                return body;
                            }

                            throw new OnvifException(GetReason(fault), IsRefusedLogin(fault) || response.StatusCode == HttpStatusCode.Unauthorized);
                        }
                    }

                    throw new OnvifException($"{(int)response.StatusCode} {response.ReasonPhrase}", response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden);
                }
            }
        }

        private static string GetReason(XElement fault)
        {
            var reason = fault?.Element(Soap + "Reason")?.Value.Trim();
            return String.IsNullOrEmpty(reason) ? "an answer that is not ONVIF" : reason;
        }

        private static bool IsRefusedLogin(XElement fault)
        {
            return fault?.Element(Soap + "Code")?.Descendants(Soap + "Value").Any(value => value.Value.EndsWith("NotAuthorized", StringComparison.Ordinal) || value.Value.EndsWith("FailedAuthentication", StringComparison.Ordinal)) == true;
        }

        private sealed class OnvifException : Exception
        {
            public OnvifException(string message, bool loginRefused)
                : base(message)
            {
                LoginRefused = loginRefused;
            }

            public bool LoginRefused { get; }
        }

        /// <summary>What is known of a camera after the first command.</summary>
        private sealed class Session
        {
            private readonly Uri camera;
            private readonly string userName;
            private readonly string password;

            /// <summary>One command after the other: a stop must not overtake the move.</summary>
            private readonly SemaphoreSlim sync = new SemaphoreSlim(1, 1);
            private Uri ptzAddress;
            private string profile;

            /// <summary>The login holds the time, a camera refuses it when its own clock shows something else.</summary>
            private TimeSpan clockDifference;
            private bool cannotStop;
            private bool zooming;

            /// <summary>The move that was not stopped yet.</summary>
            private string moving;
            private DateTime? refusedAt;

            public Session(Uri camera)
            {
                this.camera = camera;
                var userInfo = camera.UserInfo.Split(new[] { ':' }, 2);
                userName = Uri.UnescapeDataString(userInfo[0]);
                password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : String.Empty;
            }

            public async Task<string> SendAsync(string command, CancellationToken cancellationToken)
            {
                await sync.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    if (refusedAt != null && DateTime.UtcNow - refusedAt.Value < RefusedLoginPause)
                    {
                        return $"The camera refused the username or the password, it is not asked again for {RefusedLoginPause.TotalMinutes:0} minutes.";
                    }

                    refusedAt = null;
                    await ConnectAsync(cancellationToken).ConfigureAwait(false);
                    return await ExecuteAsync(command, cancellationToken).ConfigureAwait(false);
                }
                catch (OnvifException ex) when (ex.LoginRefused)
                {
                    refusedAt = DateTime.UtcNow;
                    profile = null;
                    return "The camera refuses the username or the password.";
                }
                catch (OnvifException ex)
                {
                    // It may have been set up in another way meanwhile.
                    profile = null;
                    return $"The camera answered: {ex.Message}.";
                }
                finally
                {
                    _ = sync.Release();
                }
            }

            private async Task ConnectAsync(CancellationToken cancellationToken)
            {
                if (profile != null)
                {
                    return;
                }

                var services = await GetServicesAsync(camera, cancellationToken).ConfigureAwait(false);
                if (services.Ptz == null || services.Media == null)
                {
                    throw new OnvifException("it cannot be moved with ONVIF", false);
                }

                ptzAddress = services.Ptz;
                clockDifference = await GetClockDifferenceAsync(cancellationToken).ConfigureAwait(false);
                var answer = await AskAsync(services.Media, CreateLogin(), new XElement(Media + "GetProfiles"), cancellationToken).ConfigureAwait(false);
                var profiles = answer.Descendants(Media + "Profiles").ToList();
                profile = (profiles.FirstOrDefault(item => item.Element(Schema + "PTZConfiguration") != null) ?? profiles.FirstOrDefault())?.Attribute("token")?.Value
                    ?? throw new OnvifException("it has no media profile", false);
            }

            private async Task<string> ExecuteAsync(string command, CancellationToken cancellationToken)
            {
                // The Arenti P2F ignores every other command while it turns. The stop may be missing: a newer command replaces the one that waits to be sent.
                if (command == "stop" || (moving != null && moving != command))
                {
                    await StopAsync(cancellationToken).ConfigureAwait(false);
                    moving = null;
                }

                if (Moves.TryGetValue(command, out var move))
                {
                    zooming = move.Zoom != 0;
                    await MoveAsync(move, cancellationToken).ConfigureAwait(false);
                    moving = command;
                    return null;
                }

                switch (command)
                {
                    case "stop":
                        return null;
                    case "home":
                        _ = await AskPtzAsync(cancellationToken, "GotoHomePosition").ConfigureAwait(false);
                        return null;
                }

                var parts = command.Split('/');
                if (parts.Length != 2 || (parts[0] != "preset" && parts[0] != "save") || !Int32.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    return "The ONVIF command is not known.";
                }

                // The camera gives the tokens of the presets, the ones stored here are found by their name.
                var name = $"LiveView {number.ToString(CultureInfo.InvariantCulture)}";
                var presets = (await AskPtzAsync(cancellationToken, "GetPresets").ConfigureAwait(false)).Descendants(Ptz + "Preset").ToList();
                var token = presets.FirstOrDefault(preset => preset.Element(Schema + "Name")?.Value == name)?.Attribute("token")?.Value;
                if (parts[0] == "save")
                {
                    _ = await AskPtzAsync(cancellationToken, "SetPreset", new XElement(Ptz + "PresetName", name), token == null ? null : new XElement(Ptz + "PresetToken", token)).ConfigureAwait(false);
                    return null;
                }

                token ??= presets.Select(preset => preset.Attribute("token")?.Value).FirstOrDefault(value => value == parts[1]);
                if (token == null)
                {
                    return $"The camera has no preset {number.ToString(CultureInfo.InvariantCulture)}.";
                }

                _ = await AskPtzAsync(cancellationToken, "GotoPreset", new XElement(Ptz + "PresetToken", token)).ConfigureAwait(false);
                return null;
            }

            private Task<XElement> MoveAsync((double Pan, double Tilt, double Zoom) move, CancellationToken cancellationToken)
            {
                static string Format(double value) => (value * Speed).ToString("0.0", CultureInfo.InvariantCulture);

                // A camera without zoom may refuse a move that has one.
                var velocity = zooming
                    ? new XElement(Schema + "Zoom", new XAttribute("x", Format(move.Zoom)))
                    : new XElement(Schema + "PanTilt", new XAttribute("x", Format(move.Pan)), new XAttribute("y", Format(move.Tilt)));
                return AskPtzAsync(cancellationToken, "ContinuousMove", new XElement(Ptz + "Velocity", velocity), new XElement(Ptz + "Timeout", XmlConvert.ToString(LongestMove)));
            }

            private async Task StopAsync(CancellationToken cancellationToken)
            {
                if (!cannotStop)
                {
                    try
                    {
                        _ = await AskPtzAsync(cancellationToken, "Stop", new XElement(Ptz + "PanTilt", "true"), new XElement(Ptz + "Zoom", zooming ? "true" : "false")).ConfigureAwait(false);
                        return;
                    }
                    catch (OnvifException ex) when (!ex.LoginRefused)
                    {
                        // Some cameras (e.g. of Meari: Arenti, CloudEdge) do not know Stop, and would turn until their end.
                    }
                }

                _ = await MoveAsync((0, 0, 0), cancellationToken).ConfigureAwait(false);
                cannotStop = true;
            }

            private Task<XElement> AskPtzAsync(CancellationToken cancellationToken, string operation, params XElement[] parameters)
            {
                return AskAsync(ptzAddress, CreateLogin(), new XElement(Ptz + operation, new XElement(Ptz + "ProfileToken", profile), parameters), cancellationToken);
            }

            private async Task<TimeSpan> GetClockDifferenceAsync(CancellationToken cancellationToken)
            {
                try
                {
                    var answer = await AskAsync(GetAddress(camera, "/onvif/device_service"), null, new XElement(Device + "GetSystemDateAndTime"), cancellationToken).ConfigureAwait(false);
                    var time = answer.Descendants(Schema + "UTCDateTime").FirstOrDefault();
                    int Get(string name) => Int32.Parse(time.Descendants(Schema + name).First().Value, NumberStyles.Integer, CultureInfo.InvariantCulture);
                    return time == null
                        ? TimeSpan.Zero
                        : new DateTime(Get("Year"), Get("Month"), Get("Day"), Get("Hour"), Get("Minute"), Get("Second"), DateTimeKind.Utc) - DateTime.UtcNow;
                }
                catch (Exception ex) when (ex is OnvifException || ex is FormatException || ex is OverflowException || ex is ArgumentException || ex is InvalidOperationException)
                {
                    // It is asked with the time of this computer.
                    return TimeSpan.Zero;
                }
            }

            /// <summary>The password itself is not sent, only its hash with the time and a random number.</summary>
            private XElement CreateLogin()
            {
                if (userName.Length == 0)
                {
                    return null;
                }

                var nonce = RandomNumberGenerator.GetBytes(16);
                var created = (DateTime.UtcNow + clockDifference).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
#pragma warning disable CA5350 // The standard prescribes SHA-1.
                var digest = SHA1.HashData(nonce.Concat(Encoding.UTF8.GetBytes(created + password)).ToArray());
#pragma warning restore CA5350
                return new XElement(Security + "Security",
                    new XElement(Security + "UsernameToken",
                        new XElement(Security + "Username", userName),
                        new XElement(Security + "Password", new XAttribute("Type", PasswordDigest), Convert.ToBase64String(digest)),
                        new XElement(Security + "Nonce", Convert.ToBase64String(nonce)),
                        new XElement(Utility + "Created", created)));
            }
        }
    }
}
