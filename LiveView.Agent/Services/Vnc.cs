using Database.Services;
using LiveView.Core.Services;
using Mtf.Network;
using Mtf.Network.EventArg;
using System;
using System.Security.Cryptography;

namespace LiveView.Agent.Services
{
    public static class Vnc
    {
        /// <summary>
        /// Letters and digits that cannot be mistaken for each other (no 0/O, 1/I/L).
        /// </summary>
        private const string PasswordCharacters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        private const int PasswordGroupCount = 4;
        private const int PasswordGroupLength = 4;

        /// <summary>
        /// The password of the running VNC server; null before <see cref="Start"/> or if it failed.
        /// </summary>
        public static string Password { get; private set; }

        /// <summary>
        /// Starts the VNC server with a new random password. It is not stored anywhere: it is written to the console, and
        /// the agent sends it to LiveView when it registers, encrypted with the camera stream password (see
        /// LiveViewConnector), so LiveView does not have to ask for it. Program control (starting programs, killapp) stays
        /// off: LiveView only sends keyboard and mouse input.
        /// </summary>
        public static VncServer Start()
        {
            try
            {
                Console.WriteLine("Starting VNC server...");
                var password = CreatePassword();
                var vncServer = new VncServer(new ScreenInfoProvider(), password);
                vncServer.ImageCaptureServer.Compress = AppConfig.GetBoolean(Database.Constants.ImageCaptureServerCompress);
                vncServer.ErrorOccurred += VncServer_ErrorOccurred;
                vncServer.Start();
                Console.WriteLine($"VNC server started at: {vncServer}");
                Console.WriteLine($"VNC password: {password}");
                Password = password;
                return vncServer;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                ExceptionBox.Show(ex);
                return null;
            }
        }

        /// <summary>
        /// 16 characters out of 31 (about 79 bits) in groups of four, e.g. "K7QM-2RXW-9HCT-PB4E".
        /// </summary>
        private static string CreatePassword()
        {
            var groups = new string[PasswordGroupCount];
            for (var i = 0; i < groups.Length; i++)
            {
                groups[i] = RandomNumberGenerator.GetString(PasswordCharacters, PasswordGroupLength);
            }
            return String.Join("-", groups);
        }

        private static void VncServer_ErrorOccurred(object sender, ExceptionEventArgs e)
        {
            Console.Error.WriteLine(e.Exception);
        }
    }
}
