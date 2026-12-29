using Microsoft.Extensions.Logging;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;

namespace LiveView.Core.Services
{
    /// <summary>
    /// LiveView.Agent on the computer of LiveView when LiveView starts it, see the general options. It shares the webcams and the desktop (VNC, screen cameras) of this computer.
    /// <list type="bullet">
    /// <item>It gets the address, the database and the camera stream password of LiveView in environment variables, whatever is in its own configuration file.
    /// The password of its screen cameras too, when one is set in LiveView, and whether its microphone is shared. The rest (e.g. which webcams are shared) is in its configuration file.</item>
    /// <item>It does not register the displays of the computer: LiveView has them already.</item>
    /// </list>
    /// </summary>
    public static class LocalAgent
    {
        public const string Exe = "LiveView.Agent.exe";

        /// <summary>"1" in the agent that LiveView started.</summary>
        public const string StartedByLiveViewVariable = "LIVEVIEW_LOCAL_AGENT";

        /// <summary>The connection string of LiveView. Set only when LiveView starts the agent.</summary>
        public const string ConnectionStringVariable = "LIVEVIEW_AGENT_CONNECTION_STRING";

        public static CompanionProgram Program { get; } = new CompanionProgram("agent of this computer");

        /// <summary>For the agent: true when LiveView started it.</summary>
        public static bool IsStartedByLiveView => Environment.GetEnvironmentVariable(StartedByLiveViewVariable) == "1";

        /// <summary>For the agent: the connection string it got from LiveView, null when it got none. The programs started by the agent do not get it.</summary>
        public static string TakeConnectionString()
        {
            var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable);
            Environment.SetEnvironmentVariable(ConnectionStringVariable, null);
            return connectionString;
        }

        /// <summary>True when this user runs an agent already, e.g. it was started by hand. A second one could not use its ports and its webcams.</summary>
        public static bool IsRunning()
        {
            using (var currentProcess = Process.GetCurrentProcess())
            {
                var result = false;
                foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe)))
                {
                    result |= process.SessionId == currentProcess.SessionId;
                    process.Dispose();
                }
                return result;
            }
        }

        /// <param name="screenCamerasPassword">Empty: the one in the configuration file of the agent.</param>
        /// <param name="isConnected">True when the agent has connected to LiveView.</param>
        public static void Start(ushort serverPort, string connectionString, string cameraStreamPassword, string screenCamerasPassword, bool shareMicrophone, bool compressPictures, Func<bool> isConnected, ILogger logger)
        {
            Program.Start(CreateStartInfo(AppContext.BaseDirectory, serverPort, connectionString, cameraStreamPassword, screenCamerasPassword, shareMicrophone, compressPictures), isConnected, logger);
        }

        public static ProcessStartInfo CreateStartInfo(string folder, ushort serverPort, string connectionString, string cameraStreamPassword, string screenCamerasPassword, bool shareMicrophone, bool compressPictures)
        {
            var startInfo = new ProcessStartInfo(Path.Combine(folder, Exe))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                WorkingDirectory = folder
            };
            startInfo.Environment[StartedByLiveViewVariable] = "1";
            startInfo.Environment[ConnectionStringVariable] = connectionString;
            startInfo.Environment[Database.Constants.LiveViewServerIpAddress] = IPAddress.Loopback.ToString();
            startInfo.Environment[Database.Constants.LiveViewServerListenerPort] = serverPort.ToString(CultureInfo.InvariantCulture);
            startInfo.Environment[Database.Constants.LiveViewAgentCameraStreamPassword] = cameraStreamPassword;
            if (!String.IsNullOrEmpty(screenCamerasPassword))
            {
                startInfo.Environment[Database.Constants.ScreenCamerasPassword] = screenCamerasPassword;
            }
            // Always: a microphone that is off in LiveView must not be on because of the configuration file.
            startInfo.Environment[Database.Constants.ScreenCamerasMicrophone] = shareMicrophone.ToString();
            startInfo.Environment[Database.Constants.ImageCaptureServerCompress] = compressPictures.ToString();
            return startInfo;
        }
    }
}
