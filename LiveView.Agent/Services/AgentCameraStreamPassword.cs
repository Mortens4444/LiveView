using Database.Services;
using LiveView.Core.Services.Net;
using Microsoft.Extensions.Logging;
using System;

namespace LiveView.Agent.Services
{
    /// <summary>
    /// The camera stream password of this agent: the secret it shares with LiveView. It protects the camera streams, and it
    /// encrypts the VNC password the agent sends to LiveView when it registers.
    /// </summary>
    public static class AgentCameraStreamPassword
    {
        /// <summary>
        /// Reads it from the configuration (LiveView.Agent.CameraStreamPassword); if that is empty, from the database of
        /// LiveView, which an agent can reach only if it has the connection string of LiveView's database. Read once: restart
        /// the agent after it is changed.
        /// </summary>
        /// <returns>Null if it is not available: then the cameras are not shared, and the console and the log say how to set it.</returns>
        public static string Read(ILogger logger)
        {
            var password = AppConfig.GetString(Database.Constants.LiveViewAgentCameraStreamPassword).Trim();
            if (password.Length > 0)
            {
                return password;
            }

            try
            {
                return CameraStreamPassword.Get();
            }
            catch (Exception ex)
            {
                var message = $"The cameras are not shared and LiveView will ask for the VNC password: the camera stream password is not set. " +
                    $"Set {Database.Constants.LiveViewAgentCameraStreamPassword} in the configuration of the agent to the password shown in LiveView, " +
                    $"General options, Camera streams tab, and restart the agent. ({ex.Message})";
                Console.Error.WriteLine(message);
                logger?.LogError(ex, message);
                return null;
            }
        }
    }
}
