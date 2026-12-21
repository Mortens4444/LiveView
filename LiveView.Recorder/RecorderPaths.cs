using LiveView.Recording;
using System;
using System.IO;

namespace LiveView.Recorder
{
    /// <summary>
    /// Where the recorder keeps its files.
    /// <list type="bullet">
    /// <item>Windows: the settings in %ProgramData%\Sziltech\LiveView\Recorder\recorder.json, the registration next to it (LiveView reads it),
    /// the identity in the profile of the service account, the log in %ProgramData%\Sziltech\LiveView\Logs.</item>
    /// <item>Linux: the folders systemd gives the service (ConfigurationDirectory, StateDirectory, LogsDirectory of the unit:
    /// /etc/liveview-recorder, /var/lib/liveview-recorder, /var/log/liveview-recorder); started by hand, ~/.config and ~/.local/share.</item>
    /// </list>
    /// --config &lt;file&gt; names another settings file.
    /// </summary>
    internal sealed class RecorderPaths
    {
        public const string SettingsFileName = "recorder.json";

        public string SettingsFile { get; init; }

        public string IdentityFile { get; init; }

        public string RegistrationFile { get; init; }

        /// <summary>The log folder when the settings do not name one.</summary>
        public string DefaultLogFolder { get; init; }

        public static RecorderPaths Create(string settingsFile)
        {
            if (OperatingSystem.IsWindows())
            {
                var commonFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Sziltech", "LiveView");
                return new RecorderPaths
                {
                    SettingsFile = settingsFile ?? Path.Combine(commonFolder, "Recorder", SettingsFileName),
                    IdentityFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sziltech", "LiveView", "Recorder", "identity.dat"),
                    RegistrationFile = RecorderRegistrationFile.DefaultPath,
                    DefaultLogFolder = Path.Combine(commonFolder, "Logs")
                };
            }

            var stateFolder = GetSystemdFolder("STATE_DIRECTORY") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "liveview-recorder");
            var configurationFolder = GetSystemdFolder("CONFIGURATION_DIRECTORY")
                ?? (File.Exists(Path.Combine("/etc/liveview-recorder", SettingsFileName))
                    ? "/etc/liveview-recorder"
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "liveview-recorder"));
            return new RecorderPaths
            {
                SettingsFile = settingsFile ?? Path.Combine(configurationFolder, SettingsFileName),
                IdentityFile = Path.Combine(stateFolder, "identity.json"),
                RegistrationFile = Path.Combine(stateFolder, RecorderRegistrationFile.FileName),
                DefaultLogFolder = GetSystemdFolder("LOGS_DIRECTORY") ?? Path.Combine(stateFolder, "logs")
            };
        }

        /// <summary>systemd passes the folders of the unit in these variables (several are separated by ':', the first one is used).</summary>
        private static string GetSystemdFolder(string variable)
        {
            var value = Environment.GetEnvironmentVariable(variable);
            return String.IsNullOrWhiteSpace(value) ? null : value.Split(':')[0];
        }
    }
}
