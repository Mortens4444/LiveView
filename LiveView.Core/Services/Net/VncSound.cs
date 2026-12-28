using LiveView.Core.Services.Sound;
using Microsoft.Extensions.Logging;
using Mtf.Network;
using System;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// The sound that belongs to the picture of the VNC server of an agent, for the recording of the VNC client of LiveView. Whoever knows the VNC password can
    /// listen to it. LiveView learns its port when the agent registers.
    /// </summary>
    public sealed class VncSound : IDisposable
    {
        public const string UserName = "vnc";

        private readonly MjpegServer server;

        internal VncSound(string vncPassword, SoundSources sources, IPAddress ipAddress, ILogger logger)
        {
            server = new MjpegServer(UserName, GetPassword(vncPassword), ipAddress, 0);
            server.ErrorOccurred += (sender, e) => logger.LogError($"Sound of the VNC server: {e.Exception.GetBaseException().Message}");
            ComputerSound.AddTo(server, sources, logger);
            server.Start();
        }

        public ushort Port => (ushort)server.ListenerPort;

        /// <summary>Null when no sound is shared, or it cannot be started (the reason is in the log).</summary>
        public static VncSound Start(string vncPassword, ILogger logger)
        {
            var sources = ComputerSound.GetSources();
            if (sources == SoundSources.None || String.IsNullOrEmpty(vncPassword))
            {
                return null;
            }

            try
            {
                return new VncSound(vncPassword, sources, IPAddress.Any, logger);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, $"The sound of this computer cannot be shared with the VNC client: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// The password of the sound, made from the VNC password: this one goes over the network as it is, and the VNC password, which allows to control the
        /// computer, must not.
        /// </summary>
        public static string GetPassword(string vncPassword)
        {
            return Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(vncPassword), Encoding.UTF8.GetBytes("LiveView agent VNC sound")));
        }

        public void Dispose()
        {
            server.Dispose();
        }
    }
}
