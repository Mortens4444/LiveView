using Database.Services;
using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace LiveView.Core.Services
{
    /// <summary>
    /// LiveView.WebApi (the page for phones and the API) when LiveView starts it, see the general options.
    /// <list type="bullet">
    /// <item>It gets the connection string and the cipher keys of LiveView in environment variables: it uses the same database and the same users,
    /// whatever is in its own configuration file.</item>
    /// <item>It runs in the job of LiveView: it stops with it (also when LiveView is killed).</item>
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
        private const int MaxErrorLength = 4000;

        private static readonly string[] CipherSettings =
        {
            Database.Constants.CameraPasswordCryptorKey, Database.Constants.CameraPasswordCryptorIV,
            Database.Constants.DatabaseServerPasswordCryptorKey, Database.Constants.DatabaseServerPasswordCryptorIV,
            Database.Constants.UserPasswordCryptorKey, Database.Constants.UserPasswordCryptorIV,
            Database.Constants.VideoServerPasswordCryptorKey, Database.Constants.VideoServerPasswordCryptorIV,
            Database.Constants.WindowsPasswordCryptorKey, Database.Constants.WindowsPasswordCryptorIV
        };

        /// <summary>Starts the web server. When it stops while LiveView runs (e.g. its port is in use), the reason is written to the log.</summary>
        public static void Start(string connectionString, ILogger logger)
        {
            var folder = Path.Combine(AppContext.BaseDirectory, Folder);
            var startInfo = CreateStartInfo(folder, connectionString);
            if (!File.Exists(startInfo.FileName))
            {
                throw new FileNotFoundException($"{Exe} is not in the {Folder} folder of LiveView.", startInfo.FileName);
            }

            var errors = new StringBuilder();
            var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            process.ErrorDataReceived += (sender, e) =>
            {
                lock (errors)
                {
                    if (e.Data != null && errors.Length < MaxErrorLength)
                    {
                        errors.AppendLine(e.Data);
                    }
                }
            };
            process.Exited += (sender, e) =>
            {
                // Waits for the rest of the error output too.
                process.WaitForExit();
                lock (errors)
                {
                    logger.LogError("The web server stopped, exit code: {ExitCode}. {Errors}", process.ExitCode, errors.ToString());
                }
                process.Dispose();
            };

            process.Start();
            process.BeginErrorReadLine();
            X86CameraHost.AddToJob(process);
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
