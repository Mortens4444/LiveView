using Database.Services;
using LiveView.Core.Services.Sound;
using LiveView.Recording;
using Microsoft.Extensions.Logging;
using Mtf.Network;
using Mtf.Network.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// The screens of this computer as IP cameras (MJPEG streams), so they can be added to LiveView and to the recorder like any other camera:
    /// http://address:port/screen/1 is one screen, http://address:port/screens is every screen in one picture, http://address:port/program/notepad is the window
    /// of a program that may be watched (<see cref="SharedPrograms"/>), and http://address:port/sound is the sound of the computer. Off until its password is set.
    /// It has to run on the desktop of a user: a Windows service has no screens.
    /// </summary>
    public sealed class ScreenCameras : IDisposable
    {
        public const string UserName = "screen";
        public const ushort DefaultPort = 4447;

        private const string AllScreens = "screens";
        private const byte DefaultFps = 4;

        private readonly MjpegServer server;

        internal ScreenCameras(IEnumerable<int> screenNumbers, string password, IPAddress ipAddress, ushort port, int fps, int maxWidth, SharedPrograms programs, SoundSources sound, ILogger logger)
        {
            IsLocalOnly = IPAddress.IsLoopback(ipAddress);
            server = new MjpegServer(UserName, password, ipAddress, port) { FPS = fps };
            server.ErrorOccurred += (sender, e) => logger.LogError($"Screen cameras: {e.Exception.GetBaseException().Message}");
            foreach (var number in screenNumbers)
            {
                server.AddSource($"screen/{number}", new ScreenCameraImageSource(number) { MaxWidth = maxWidth });
            }
            server.AddSource(AllScreens, new ScreenCameraImageSource { MaxWidth = maxWidth });
            server.SourceResolver = name => programs.GetSource(name, maxWidth);
            ComputerSound.AddTo(server, sound, logger);
        }

        /// <summary>The URLs of the cameras, without the user name and the password.</summary>
        public IReadOnlyList<string> Addresses { get; private set; } = Array.Empty<string>();

        /// <summary>True when only the programs of this computer can watch them.</summary>
        public bool IsLocalOnly { get; }

        internal IEnumerable<string> Names => server.SourceNames;

        internal int Port => server.ListenerPort;

        /// <summary>Starts it with the settings of the configuration file. Null when it is off, or cannot be started (the reason is in the log).</summary>
        public static ScreenCameras Start(ILogger logger)
        {
            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            var password = AppConfig.GetString(Database.Constants.ScreenCamerasPassword).Trim();
            if (password.Length == 0)
            {
                return null;
            }

            ScreenCameras result = null;
            try
            {
                var address = AppConfig.GetString(Database.Constants.ScreenCamerasIpAddress).Trim();
                var ipAddress = address.Length == 0 ? IPAddress.Loopback : IPAddress.Parse(address);
                var programs = new SharedPrograms(AppConfig.GetString(Database.Constants.ScreenCamerasPrograms));
                var sound = ComputerSound.GetSources();
                result = new ScreenCameras(Screens.GetAll().Select(screen => screen.Number), password, ipAddress,
                    AppConfig.GetUInt16(Database.Constants.ScreenCamerasPort, DefaultPort),
                    AppConfig.GeByte(Database.Constants.ScreenCamerasFps, DefaultFps),
                    AppConfig.GetInt32(Database.Constants.ScreenCamerasMaxWidth), programs, sound, logger);
                result.Listen();

                var host = ipAddress.Equals(IPAddress.Any) ? Dns.GetHostName() : ipAddress.ToString();
                result.Addresses = result.Names.Concat(programs.CameraNames).Select(name => $"http://{host}:{result.Port}/{name}").ToList();
                logger.LogInformation($"The screens of this computer are cameras (user name: {UserName}, password: {Database.Constants.ScreenCamerasPassword}): {String.Join(", ", result.Addresses)}");
                if (sound != SoundSources.None)
                {
                    logger.LogInformation($"Their sound ({sound}): http://{host}:{result.Port}/{ScreenSoundReader.Path}");
                }
                return result;
            }
            catch (Exception ex)
            {
                // E.g. the port is in use, or the address is wrong.
                logger.LogError(ex, $"The screens of this computer cannot be shared as cameras: {ex.Message}");
                result?.Dispose();
                return null;
            }
        }

        internal void Listen()
        {
            server.Start();
        }

        public void Dispose()
        {
            server.Dispose();
        }
    }
}
