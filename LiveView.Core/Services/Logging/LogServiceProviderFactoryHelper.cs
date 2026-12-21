using Database.Interfaces;
using Database.Models;
using Database.Services;
using LiveView.Recording.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.MessageBoxes.Exceptions;
using Mtf.Permissions.Services;
using System;
using System.Diagnostics;

namespace LiveView.Core.Services.Logging
{
    public static class LogServiceProviderFactoryHelper
    {
        /// <summary>
        /// The file log of this process, or null when the log is not written to a file. In in-memory mode it is always written,
        /// because the log repository is lost when the application closes; otherwise the Log.ToFile setting turns it on.
        /// </summary>
        public static FileLoggerProvider FileLog { get; private set; }

        public static void RegisterLogServices(ServiceCollection services)
        {
            FileLog = CreateFileLog();
            Register(services);
        }

        private static void Register(ServiceCollection services)
        {
            services.AddLogging(builder =>
            {
                builder.ClearProviders();
                builder.AddConsole();
                builder.Services.AddSingleton<ILoggerProvider>(sp => new LogRepositoryLoggerProvider(
                    sp.GetRequiredService<PermissionManager<Database.Models.User>>(),
                    sp.GetRequiredService<ILogRepository>()
                ));
                if (FileLog != null)
                {
                    builder.AddProvider(FileLog);
                }
            });
        }

        private static FileLoggerProvider CreateFileLog()
        {
            if (!DatabaseInitializer.IsInMemoryStorage && !AppConfig.GetBoolean(Database.Constants.LogToFile))
            {
                return null;
            }

            try
            {
                return new FileLoggerProvider(DefaultFileLogFolder, Process.GetCurrentProcess().ProcessName, GetLogEntryMessage, exception => exception.GetDetails());
            }
            catch (Exception ex) when (ex is ArgumentException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>%LOCALAPPDATA%\Sziltech\LiveView\Logs: the user running LiveView can always write it.</summary>
        public static string DefaultFileLogFolder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sziltech", "LiveView", "Logs");

        /// <summary>The LiveView log calls pass a LogEntry as the state (see LogRepositoryLogger); null for any other state.</summary>
        public static string GetLogEntryMessage(object state)
        {
            if (!(state is LogEntry logEntry))
            {
                return null;
            }

            return logEntry.OperationId.HasValue
                ? $"(operation {logEntry.OperationId}) {logEntry.OtherInformation}"
                : logEntry.OtherInformation;
        }
    }
}
