using Database.Interfaces;
using Database.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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

        /// <summary>Always writes the log to a file in <paramref name="fileLogFolder"/> too (e.g. a service, whose log must be found without LiveView).</summary>
        public static void RegisterLogServices(ServiceCollection services, string fileLogFolder)
        {
            FileLog = new FileLoggerProvider(fileLogFolder, Process.GetCurrentProcess().ProcessName);
            Register(services);
        }

        private static void Register(ServiceCollection services)
        {
#if NET452 || NET462
            services.AddSingleton<ILoggerFactory>(sp =>
            {
                return LoggerFactory.Create(builder =>
                {
                    builder.ClearProviders();
                    builder.AddConsole();
                    builder.AddProvider(new LogRepositoryLoggerProvider(
                        sp.GetRequiredService<PermissionManager<Database.Models.User>>(),
                        sp.GetRequiredService<ILogRepository>()));
                    if (FileLog != null)
                    {
                        builder.AddProvider(FileLog);
                    }
                });
            });
            services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
#else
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
#endif
        }

        private static FileLoggerProvider CreateFileLog()
        {
            if (!DatabaseInitializer.IsInMemoryStorage && !AppConfig.GetBoolean(Database.Constants.LogToFile))
            {
                return null;
            }

            try
            {
                return new FileLoggerProvider(FileLoggerProvider.DefaultFolder, Process.GetCurrentProcess().ProcessName);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
