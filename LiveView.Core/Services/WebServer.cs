using Database.Services;
using Microsoft.Extensions.Logging;
using Mtf.Network.Services;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace LiveView.Core.Services
{
    /// <summary>
    /// LiveView.WebApi (the page for phones and the API) when LiveView starts it, see the general options.
    /// <list type="bullet">
    /// <item>It gets the connection string and the cipher keys of LiveView in environment variables: it uses the same database and the same users,
    /// whatever is in its own configuration file.</item>
    /// <item>It stops with LiveView, see <see cref="CompanionProgram"/>.</item>
    /// </list>
    /// </summary>
    public static class WebServer
    {
        public const string Exe = "LiveView.WebApi.exe";

        /// <summary>Next to LiveView, in its own folder: its libraries can have other versions than the ones of LiveView.</summary>
        public const string Folder = "WebApi";

        public const int Port = 7125;

        /// <summary>The connection string of LiveView. Set only when LiveView starts the web server.</summary>
        public const string ConnectionStringVariable = "LIVEVIEW_WEB_SERVER_CONNECTION_STRING";

        private const string JwtSigningKey = "JwtSigningKey";

        private static readonly string[] CipherSettings =
        {
            Database.Constants.CameraPasswordCryptorKey, Database.Constants.CameraPasswordCryptorIV,
            Database.Constants.DatabaseServerPasswordCryptorKey, Database.Constants.DatabaseServerPasswordCryptorIV,
            Database.Constants.UserPasswordCryptorKey, Database.Constants.UserPasswordCryptorIV,
            Database.Constants.VideoServerPasswordCryptorKey, Database.Constants.VideoServerPasswordCryptorIV,
            Database.Constants.WindowsPasswordCryptorKey, Database.Constants.WindowsPasswordCryptorIV
        };

        public static CompanionProgram Program { get; } = new CompanionProgram("web server");

        /// <summary>The addresses to open on the phone, one for every network of this computer.</summary>
        public static IEnumerable<string> GetAddresses()
        {
            return NetUtils.GetLocalIPAddresses(AddressFamily.InterNetwork).Select(address => $"https://{address}:{Port}/mobile/");
        }

        public static void Start(string connectionString, ILogger logger)
        {
            Program.Start(CreateStartInfo(Path.Combine(AppContext.BaseDirectory, Folder), connectionString), IsListening, logger);
        }

        private static bool IsListening()
        {
            try
            {
                return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(endPoint => endPoint.Port == Port);
            }
            catch (NetworkInformationException)
            {
                return false;
            }
        }

        public static ProcessStartInfo CreateStartInfo(string folder, string connectionString)
        {
            var startInfo = new ProcessStartInfo(Path.Combine(folder, Exe))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                // It serves the wwwroot folder of its working directory.
                WorkingDirectory = folder
            };
            foreach (var setting in CipherSettings)
            {
                startInfo.Environment[setting] = AppConfig.GetString(setting);
            }

            // Random when it is not set: after a restart of LiveView everybody has to log in again on the phones.
            var jwtSigningKey = AppConfig.GetString(JwtSigningKey);
            startInfo.Environment[JwtSigningKey] = String.IsNullOrWhiteSpace(jwtSigningKey) ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)) : jwtSigningKey;
            startInfo.Environment[ConnectionStringVariable] = connectionString;
            // It runs on when another user event is selected, so it does not keep the one selected at its start.
            startInfo.Environment.Remove(PermissionSetter.UserEventIdVariable);
            startInfo.Environment["ASPNETCORE_URLS"] = $"https://0.0.0.0:{Port}";
            return startInfo;
        }
    }
}
