using Database.Services;
using Microsoft.Extensions.Logging;
using Mtf.Network;
using Mtf.Network.Interfaces;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// Video files as IP cameras (MJPEG streams): http://address:port/video/name plays name.avi over and over. They have the user name, the password and the address
    /// of the <see cref="ScreenCameras"/>, but a port of their own, because they need more images per second.
    /// </summary>
    public sealed class VideoCameras : IDisposable
    {
        public const ushort DefaultPort = 4448;

        private const string Prefix = "video/";
        private const int MaxFps = 25;

        private readonly MjpegServer server;
        private readonly List<IDisposable> videos = new List<IDisposable>();

        /// <param name="open">Makes the image source of a file; it is disposed here when it can be.</param>
        internal VideoCameras(IEnumerable<string> files, string password, IPAddress ipAddress, ushort port, Func<string, IImageSource> open, ILogger logger)
        {
            IsLocalOnly = IPAddress.IsLoopback(ipAddress);
            server = new MjpegServer(ScreenCameras.UserName, password, ipAddress, port) { FPS = MaxFps };
            server.ErrorOccurred += (sender, e) => logger.LogError($"Video cameras: {e.Exception.GetBaseException().Message}");
            foreach (var file in files)
            {
                var video = open(file);
                if (video is IDisposable disposable)
                {
                    videos.Add(disposable);
                }
                server.AddSource(GetName(file), video);
            }
        }

        /// <summary>The URLs of the cameras, without the user name and the password.</summary>
        public IReadOnlyList<string> Addresses { get; private set; } = Array.Empty<string>();

        /// <summary>True when only the programs of this computer can watch them.</summary>
        public bool IsLocalOnly { get; }

        internal IEnumerable<string> Names => server.SourceNames;

        internal int Port => server.ListenerPort;

        /// <summary>Starts it with the address and the password of the screen cameras. Null when there are no files or no password, or it cannot be started (the reason is in the log).</summary>
        public static VideoCameras Start(IReadOnlyCollection<string> files, Func<string, IImageSource> open, ILogger logger)
        {
            if (files.Count == 0)
            {
                return null;
            }

            var password = AppConfig.GetString(Database.Constants.ScreenCamerasPassword).Trim();
            if (password.Length == 0)
            {
                logger.LogInformation($"The video files are not shared as IP cameras: the screen cameras have no password ({Database.Constants.ScreenCamerasPassword}).");
                return null;
            }

            foreach (var missing in files.Where(file => !File.Exists(file)))
            {
                logger.LogWarning($"The video file {missing} is not shared as a camera: it does not exist.");
            }

            VideoCameras result = null;
            try
            {
                var address = AppConfig.GetString(Database.Constants.ScreenCamerasIpAddress).Trim();
                var ipAddress = address.Length == 0 ? IPAddress.Loopback : IPAddress.Parse(address);
                result = new VideoCameras(files.Where(File.Exists), password, ipAddress, AppConfig.GetUInt16(Database.Constants.VideoCamerasPort, DefaultPort), open, logger);
                result.Listen();

                var host = ipAddress.Equals(IPAddress.Any) ? Dns.GetHostName() : ipAddress.ToString();
                result.Addresses = result.Names.Select(name => $"http://{host}:{result.Port}/{name}").ToList();
                logger.LogInformation($"The video files are cameras (user name: {ScreenCameras.UserName}, password: {Database.Constants.ScreenCamerasPassword}): {String.Join(", ", result.Addresses)}");
                return result;
            }
            catch (Exception ex)
            {
                // E.g. the port is in use, or two files have the same name.
                logger.LogError(ex, $"The video files cannot be shared as cameras: {ex.Message}");
                result?.Dispose();
                return null;
            }
        }

        internal void Listen()
        {
            server.Start();
        }

        /// <summary>video/ and the name of the file without its extension; what cannot be in the name of a source is replaced.</summary>
        internal static string GetName(string file)
        {
            var name = Path.GetFileNameWithoutExtension(file);
            return Prefix + String.Concat(name.Select(character => Char.IsAsciiLetterOrDigit(character) || character == '-' || character == '_' || character == '.' ? character : '_'));
        }

        public void Dispose()
        {
            server.Dispose();
            videos.ForEach(video => video.Dispose());
        }
    }
}
