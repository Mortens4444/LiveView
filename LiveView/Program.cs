using Database.Interfaces;
using Database.Models;
using LiveView.Core.Dto;
using LiveView.Core.Services;
using LiveView.Core.Services.Logging;
using LiveView.Core.Services.Net;
using LiveView.Forms;
using LiveView.Services;
using LiveView.Services.Coloring;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.MessageBoxes;
using Mtf.MessageBoxes.Exceptions;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Mtf.LanguageService;
using Database.Services;
using Mtf.Extensions;
using LiveView.Core.Interfaces;

namespace LiveView
{
    internal static class Program
    {
        public static ExceptionHandler ExceptionHandler { get; } = new ExceptionHandler();

        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            ExceptionHandler.CatchUnhandledExceptions();
#if DEBUG
            // Never in a Release build: the App.config (ShowDebugInfo is true in it) is the same for both, and the users should not get a stack trace.
            ExceptionHandler.SetShowDebugInfo(AppConfig.GetBoolean(Database.Constants.ShowDebugInfo));
#endif
            PreloadSlowStartupParts();
            //CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo("hu-HU");
            //CultureInfo.DefaultThreadCurrentCulture = new CultureInfo("hu-HU");

            ApplicationConfiguration.Initialize();

            if (!TryInitializeDatabase())
            {
                DatabaseInitializer.UseInMemoryStorage();
            }

            LiveViewTranslator.Translate();

            var serviceProvider = ServiceProviderFactory.Create();
            //using (var serviceProvider = ServiceProviderFactory.Create())
            {
                var exceptionLogger = serviceProvider.GetRequiredService<ILogger<ExceptionHandler>>();

                ExceptionHandler.SetLogger(new ExceptionHandlerLogger(exceptionLogger));

                StartupDataInitializer.Initialize(serviceProvider);
                DarkMode.Start(serviceProvider.GetRequiredService<IGeneralOptionsRepository>());
                EnsureCameraStreamPassword(exceptionLogger);

                var mainForm = serviceProvider.GetRequiredService<MainForm>();
                if (DatabaseInitializer.IsInMemoryStorage)
                {
                    mainForm.Text += " - IN-MEMORY MODE (only cameras and settings are saved)";
                    InMemoryModeBanner.Attach(mainForm);
                    exceptionLogger.LogWarning($"LiveView runs in in-memory mode, the database is not available: {InMemoryModeBanner.Reason}");
                }

                Application.Run(mainForm);
            }
        }

        /// <summary>
        /// Makes the camera stream password now if there is none yet, before any camera window is started: in in-memory mode
        /// the windows started by LiveView only read the saved settings, they cannot make one that the others would know.
        /// </summary>
        private static void EnsureCameraStreamPassword(ILogger logger)
        {
            try
            {
                _ = CameraStreamPassword.Get();
            }
            catch (Exception ex)
            {
                // The camera windows of the agents will report it; LiveView itself can run on.
                logger.LogError(ex, "The camera stream password cannot be read or made.");
            }
        }

        /// <summary>
        /// The two slowest parts of the start are independent of the database, so they run in the background
        /// while the database is checked (and its warning is read), instead of one after the other on the UI thread:
        /// the hardware key lookup in the static constructor of <see cref="MainForm"/> (about 8 seconds when there is no key)
        /// and the parsing of the language file (Languages.ods, about 3-4 seconds).
        /// Both are thread safe: the runtime runs a static constructor only once (other threads wait for it, a failure is rethrown
        /// to every user of the type) and <see cref="Lng.AllLanguageElements"/> loads under a lock.
        /// When a preload fails, the same error occurs again where the part is used first, exactly as without preloading.
        /// </summary>
        private static void PreloadSlowStartupParts()
        {
            Task.Run(() => RuntimeHelpers.RunClassConstructor(typeof(MainForm).TypeHandle));
            Task.Run(() => Lng.AllLanguageElements);
        }

        /// <summary>
        /// Connects to the database and creates it if needed. When that is not possible the user is warned
        /// and the caller falls back to the in-memory storage, so the application can still be started.
        /// </summary>
        internal static bool TryInitializeDatabase()
        {
            string reason;
            var renewalOffered = false;
            while (true)
            {
                try
                {
                    if (DatabaseInitializer.Initialize("MasterConnectionString"))
                    {
                        DatabaseInitializer.CreateDatabase();
                        return true;
                    }

                    reason = "The 'MasterConnectionString' connection string is not configured.";
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex);
                    reason = ex.GetBaseException().Message;

                    // An expired or untrusted certificate of the local SQL Server can be renewed here (as administrator), then it is tried once more.
                    if (!renewalOffered)
                    {
                        renewalOffered = true;
                        if (SqlServerCertificateRenewal.OfferRenewal(ex, DatabaseInitializer.ConnectionString))
                        {
                            continue;
                        }
                    }
                }

                break;
            }

            InMemoryModeBanner.Reason = reason;

            // Closes itself after DatabaseWarningTimeoutInMs (the countdown is on the OK button, the pin keeps it open),
            // so an unattended start (e.g. after a power failure) does not stop here.
            using (var owner = new TopMostDialogOwner())
            {
                InfoBox.Show(
                    owner.Form,
                    "Database not available",
                    $"The database is not available:{Environment.NewLine}{reason}{Environment.NewLine}{Environment.NewLine}" +
                    "The application starts with temporary in-memory storage. Video servers, cameras, options, window positions and display settings are saved to:" + Environment.NewLine +
                    DatabaseInitializer.InMemoryStorageFilePath + Environment.NewLine + Environment.NewLine +
                    "Everything else you create or change (users, groups, grids, sequences, logs) " +
                    "is kept only while the application is running and is lost when it is closed." + Environment.NewLine + Environment.NewLine +
                    "To use the database, fix the connection strings (or start the SQL Server) and restart the application.",
                    DatabaseWarningTimeoutInMs);
            }

            return false;
        }

        private const int DatabaseWarningTimeoutInMs = 10000;

        private static void DeleteDisplaysFromRepository(IDisplayRepository displayRepository, ReadOnlyCollection<Display> displays, List<DisplayDto> currentDisplays)
        {
            foreach (var display in displays)
            {
                if (currentDisplays.FirstOrDefault(d => !d.IsRemote && d.GetId() == display.Id) == null)
                {
                    displayRepository.Delete(display.Id);
                }
            }
        }
    }
}