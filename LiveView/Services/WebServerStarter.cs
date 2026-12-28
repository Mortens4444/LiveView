using Database.Enums;
using Database.Interfaces;
using Database.Services;
using LiveView.Core.Services;
using LiveView.Extensions;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Enums;
using System;

namespace LiveView.Services
{
    /// <summary>Starts the web server (LiveView.WebApi, the page for phones), see <see cref="WebServer"/>. It stops with LiveView.</summary>
    public static class WebServerStarter
    {
        /// <summary>For the start of LiveView: only when it is turned on in the general options.</summary>
        public static void StartWhenTurnedOn<TLoggerType>(IGeneralOptionsRepository generalOptionsRepository, ILogger<TLoggerType> logger)
        {
            if (generalOptionsRepository.Get(Setting.StartWebServerWhenProgramStarts, false))
            {
                Start(logger);
            }
        }

        /// <returns>Why it could not be started, null when it is started. It may still fail later (e.g. its port is in use), its state shows that.</returns>
        public static string Start<TLoggerType>(ILogger<TLoggerType> logger)
        {
            if (DatabaseInitializer.IsInMemoryStorage)
            {
                const string reason = "The web server is not started: it needs the database, but LiveView runs in in-memory mode.";
                WebServer.Program.Fail(reason);
                logger.LogWarning(ApplicationManagementPermissions.Start, reason);
                return reason;
            }

            try
            {
                WebServer.Start(DatabaseInitializer.ConnectionString, logger);
                logger.LogInfo(ApplicationManagementPermissions.Start, "Web server started: {0}", String.Join(", ", WebServer.GetAddresses()));
                return null;
            }
            catch (Exception ex)
            {
                WebServer.Program.Fail(ex.Message);
                logger.LogException(ex, "The web server could not be started.");
                return ex.Message;
            }
        }
    }
}
