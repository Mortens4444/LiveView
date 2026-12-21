using Database.Models;
using Database.Repositories;
using Database.Repositories.InMemory;
using Database.Services.PasswordHashers;
using Mtf.Database;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Linq;

namespace Database.Services
{
    public static class DatabaseInitializer
    {
        public static string ConnectionString { get; set; }

        /// <summary>
        /// True when the application runs without a database: every repository keeps its data in memory
        /// (see <see cref="UseInMemoryStorage"/>) and nothing is saved when the application exits.
        /// </summary>
        public static bool IsInMemoryStorage { get; private set; }

        /// <summary>
        /// Switches to in-memory repositories and loads the built-in data (users, groups, ...) that a new database would contain.
        /// The video servers and cameras (with their permissions and functions), the general and personal options (window positions too)
        /// and the display settings are kept in <see cref="InMemoryStorageFilePath"/>, so they survive a restart.
        /// Call it before the service provider is created, because the repositories are registered based on <see cref="IsInMemoryStorage"/>.
        /// </summary>
        /// <param name="readOnly">
        /// True for the applications started by LiveView (see <see cref="IsInMemoryStorageRequested"/>):
        /// they read the cameras from <see cref="InMemoryStorageFilePath"/>, but only LiveView writes the file.
        /// </param>
        public static void UseInMemoryStorage(bool readOnly = false)
        {
            UseInMemoryStorage(InMemoryPersistence.DefaultFilePath, readOnly);
        }

        /// <summary>
        /// In-memory mode with the cameras of <paramref name="filePath"/>, e.g. the recorder service (another account) reading the file of a LiveView
        /// that runs without a database. See <see cref="ReloadInMemoryStorage"/>.
        /// </summary>
        public static void UseInMemoryStorage(string filePath, bool readOnly)
        {
            IsInMemoryStorage = true;
            InMemoryPersistence.Enable(filePath, readOnly);
            InMemoryDataSeeder.Seed();

            // Inherited by every process started from now on (CameraApp, Sequence...), so they do not try to reach the database either.
            Environment.SetEnvironmentVariable(InMemoryStorageEnvironmentVariable, "1");
        }

        /// <summary>Set by <see cref="UseInMemoryStorage"/> for the child processes of an application that runs without a database.</summary>
        public const string InMemoryStorageEnvironmentVariable = "LIVEVIEW_IN_MEMORY_STORAGE";

        /// <summary>
        /// True when this process was started by an application (LiveView) that runs in in-memory mode.
        /// Such a process must use the in-memory storage too, the database is not available (or not the one the parent uses).
        /// </summary>
        public static bool IsInMemoryStorageRequested => Environment.GetEnvironmentVariable(InMemoryStorageEnvironmentVariable) == "1";

        /// <summary>Reads the cameras and the settings from the file of the in-memory mode again (another process wrote it).</summary>
        public static void ReloadInMemoryStorage()
        {
            InMemoryPersistence.Load();
        }

        /// <summary>The file that stores the cameras and the settings in in-memory mode.</summary>
        public static string InMemoryStorageFilePath => InMemoryPersistence.DefaultFilePath;

        public static bool Initialize(string connectionStringName)
        {
            try
            {
                var config = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.None);
                if (config.ConnectionStrings.SectionInformation.IsProtected)
                {
                    config.ConnectionStrings.SectionInformation.UnprotectSection();
                    //config.Save();
                    ConfigurationManager.RefreshSection("connectionStrings");
                }

                BaseRepository.CommandTimeout = 600;
                ConfigureScripts();
                ConnectionString = ConfigurationManager.ConnectionStrings[connectionStringName]?.ConnectionString;
                return ConnectionString != null;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                throw;
            }
        }

        /// <summary>
        /// Tells Mtf.Database where the SQL scripts are: embedded in this assembly, in a subfolder per entity
        /// (Scripts\LogEntry\InsertLogEntry.sql is the script LogEntry.InsertLogEntry), as the generic repositories expect.
        /// </summary>
        public static void ConfigureScripts()
        {
            BaseRepository.DatabaseScriptsAssembly = typeof(CameraRepository).Assembly;
            BaseRepository.DatabaseScriptsLocation = "Database.Scripts";
        }

        /// <summary>The subfolder of the scripts that create the database and run the migrations (Scripts\Setup).</summary>
        private const string SetupScripts = "Setup.";

        public static void CreateDatabase()
        {
            new Mtf.Database.BaseRepository(ConnectionString).ExecuteWithoutTransaction(SetupScripts + "CreateDatabase");
            Mtf.Database.BaseRepository.CommandTimeout = 150;
            new Mtf.Database.BaseRepository(ConnectionString).ExecuteWithoutTransaction(SetupScripts + "CreateUser");
            ConnectionString = ConfigurationManager.ConnectionStrings["LiveViewConnectionString"]?.ConnectionString;
            new Mtf.Database.BaseRepository(ConnectionString).Execute(SetupScripts + "CreateTables");
            // Outside a transaction: CREATE LOGIN is a server level statement.
            new Mtf.Database.BaseRepository(ConnectionString).ExecuteWithoutTransaction(SetupScripts + "CreateRecorderLogin");
            Migrate();
        }

        private static void Migrate()
        {
            const string insertInitialData = "InsertInitialData";
            var migrationsToExecute = new string[] { insertInitialData };
            var migrationParams = new Dictionary<string, object>
                {
                    {
                        insertInitialData,
                        new
                        {
                            SziltechUserName = UserPasswordHasher.UsernameEncrypt("Sziltech"),
                            AdminUserName = UserPasswordHasher.UsernameEncrypt("admin")
                        }
                    }
                };

            var repository = new Mtf.Database.BaseRepository(ConnectionString);
            var migrationRepository = new MigrationRepository();
            var migrations = migrationRepository.SelectAll();
            foreach (var migrationToExecute in migrationsToExecute)
            {
                if (!migrations.Any(migration => migration.Name == migrationToExecute))
                {
                    // The name of the migration (stored in the Migrations table) is the name of its script, without the subfolder.
                    if (migrationParams.TryGetValue(migrationToExecute, out var value))
                    {
                        repository.Execute(SetupScripts + migrationToExecute, value);
                    }
                    else
                    {
                        repository.Execute(SetupScripts + migrationToExecute);
                    }
                    migrationRepository.Insert(new Migration { Name = migrationToExecute });
                }
            }
        }
    }
}
