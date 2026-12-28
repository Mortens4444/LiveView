using Database.Enums;
using Database.Interfaces;
using Database.Services;
using Database.Services.PasswordHashers;
using LiveView.Core.Services;
using LiveView.Core.Services.Net;
using LiveView.Dto;
using LiveView.Extensions;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Enums;
using System;
using System.Linq;
using System.Net;
using System.Security.Cryptography;

namespace LiveView.Services
{
    /// <summary>Starts the agent of this computer (its webcams and desktop) with the general options, see <see cref="LocalAgent"/>.</summary>
    public static class LocalAgentStarter
    {
        /// <summary>The encrypted password is much longer, and it has to fit into the 256 characters of the Options table.</summary>
        public const int MaxScreenCamerasPasswordLength = 32;

        /// <summary>Starts it when it is turned on in the general options. It stops with LiveView.</summary>
        public static void Start(IGeneralOptionsRepository generalOptionsRepository, ILogger logger)
        {
            if (!generalOptionsRepository.Get(Setting.StartAgentWhenProgramStarts, false))
            {
                return;
            }

            if (!Globals.IsServerStarted)
            {
                const string reason = "The agent of this computer is not started: it could not connect, the server of LiveView does not run.";
                LocalAgent.Program.Fail(reason);
                logger.LogWarning(reason);
                return;
            }

            try
            {
                if (LocalAgent.IsRunning())
                {
                    // It uses its own configuration, so it may belong to another LiveView.
                    logger.LogWarning("The agent of this computer is not started, one is running already.");
                    return;
                }

                LocalAgent.Start(AppConfig.GetUInt16(Database.Constants.LiveViewServerListenerPort), DatabaseInitializer.ConnectionString, CameraStreamPassword.Get(),
                    GetScreenCamerasPassword(generalOptionsRepository), () => Globals.AgentInfos.Values.Any(IsOnThisComputer), logger);
                logger.LogInformation("The agent of this computer is started.");
            }
            catch (Exception ex)
            {
                LocalAgent.Program.Fail(ex.Message);
                logger.LogError(ex, "The agent of this computer could not be started.");
            }
        }

        /// <summary>For a change of its settings: it reads them only when it starts.</summary>
        public static void Restart(IGeneralOptionsRepository generalOptionsRepository, ILogger logger)
        {
            if (LocalAgent.Program.State != Core.Enums.CompanionProgramState.NotStarted)
            {
                LocalAgent.Program.Stop();

                // Now, not when its silence is noticed: the new one would seem to be connected already.
                foreach (var agent in Globals.AgentInfos.Where(agent => IsOnThisComputer(agent.Value)).ToList())
                {
                    Globals.RemoveAgent(agent.Key);
                }
            }

            Start(generalOptionsRepository, logger);
        }

        public static bool IsOnThisComputer(AgentInfo agent)
        {
            return String.Equals(agent?.HostName, Dns.GetHostName(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Empty when it is not set in LiveView, or it cannot be read (it was stored with other cipher keys).</summary>
        public static string GetScreenCamerasPassword(IGeneralOptionsRepository generalOptionsRepository)
        {
            var stored = generalOptionsRepository.Get(Setting.ScreenCamerasPassword, String.Empty);
            if (String.IsNullOrEmpty(stored))
            {
                return String.Empty;
            }

            try
            {
                return CameraPasswordCryptor.PasswordDecrypt(stored);
            }
            catch (Exception ex) when (ex is CryptographicException || ex is FormatException)
            {
                return String.Empty;
            }
        }

        public static void SetScreenCamerasPassword(IGeneralOptionsRepository generalOptionsRepository, string password)
        {
            generalOptionsRepository.Set(Setting.ScreenCamerasPassword, String.IsNullOrEmpty(password) ? String.Empty : CameraPasswordCryptor.PasswordEncrypt(password));
        }
    }
}
