using System;
using System.IO;
using System.Text.Json;

namespace LiveView.Recording
{
    /// <summary>
    /// The recorder service writes where it can be reached (<see cref="RecorderEndpoint"/>) to this file at its start and then every 30 seconds:
    /// LiveView on the same computer finds it here, <see cref="RecorderEndpoint.LastSeenUtc"/> tells it whether the service still runs.
    /// It also holds the connection URL for LiveView on other computers.
    /// </summary>
    public static class RecorderRegistrationFile
    {
        public const string FileName = "registration.json";

        /// <summary>
        /// %ProgramData%\Sziltech\LiveView\Recorder\registration.json on Windows: readable by the users of the computer (LiveView runs as one of them).
        /// The service writes it there; on Linux it writes it to its state folder instead (no LiveView runs there).
        /// </summary>
        public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Sziltech", "LiveView", "Recorder", FileName);

        public static void Write(RecorderEndpoint endpoint, string path)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException(nameof(endpoint));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var stored = new StoredEndpoint
            {
                MachineName = endpoint.MachineName,
                Address = endpoint.Address,
                Port = endpoint.Port,
                CertificateHash = endpoint.CertificateHash,
                AccessKey = endpoint.AccessKey,
                LastSeenUtc = endpoint.LastSeenUtc,
                ConnectionUrl = endpoint.ToConnectionUrl()
            };
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(stored, RecorderSettings.JsonOptions));
            File.Move(temporary, path, true);
        }

        /// <summary>Null when there is no file or it cannot be read.</summary>
        public static RecorderEndpoint Read(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                var stored = JsonSerializer.Deserialize<StoredEndpoint>(File.ReadAllText(path), RecorderSettings.JsonOptions);
                return stored == null ? null : new RecorderEndpoint
                {
                    MachineName = stored.MachineName,
                    Address = stored.Address,
                    Port = stored.Port,
                    CertificateHash = stored.CertificateHash,
                    AccessKey = stored.AccessKey,
                    LastSeenUtc = DateTime.SpecifyKind(stored.LastSeenUtc, DateTimeKind.Utc)
                };
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                return null;
            }
        }

        private sealed class StoredEndpoint
        {
            public string MachineName { get; set; }

            public string Address { get; set; }

            public int Port { get; set; }

            public string CertificateHash { get; set; }

            public string AccessKey { get; set; }

            public DateTime LastSeenUtc { get; set; }

            /// <summary>Only for the reader of the file: the line to set in LiveView on another computer.</summary>
            public string ConnectionUrl { get; set; }
        }
    }
}
