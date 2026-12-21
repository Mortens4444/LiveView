using Database.Interfaces;
using Database.Models;
using Database.Services.PasswordHashers;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Publishes where the recorder service can be reached: in the Recorders table (every LiveView using the database finds it),
    /// or, without a database, in <see cref="FilePath"/> (only the computer of the service finds it). The service calls <see cref="Publish"/>
    /// at its start and then regularly: <see cref="RecorderEndpoint.LastSeenUtc"/> tells the clients it is still running.
    /// </summary>
    public sealed class RecorderRegistration
    {
        private readonly Func<IRecorderRepository> repositoryFactory;
        private readonly ILogger logger;
        private readonly string filePath;
        private string lastError;

        /// <param name="repositoryFactory">Null: no database, the file is written.</param>
        /// <param name="filePath">The registration file; null: <see cref="FilePath"/>.</param>
        public RecorderRegistration(Func<IRecorderRepository> repositoryFactory, ILogger logger, string filePath = null)
        {
            this.repositoryFactory = repositoryFactory;
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.filePath = filePath ?? FilePath;
        }

        /// <summary>%ProgramData%\Sziltech\LiveView\Recorder\registration.json: readable by the users of the computer.</summary>
        public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Sziltech", "LiveView", "Recorder", "registration.json");

        public void Publish(RecorderEndpoint endpoint)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException(nameof(endpoint));
            }

            endpoint.LastSeenUtc = DateTime.UtcNow;
            try
            {
                if (repositoryFactory != null)
                {
                    PublishToDatabase(endpoint);
                }
                else
                {
                    WriteFile(endpoint, filePath);
                }

                lastError = null;
            }
            catch (Exception ex)
            {
                // Logged once, not every 30 seconds; the next Publish tries again.
                if (lastError != ex.Message)
                {
                    lastError = ex.Message;
                    logger.LogError($"The recorder cannot publish its address: {ex.Message}");
                }
            }
        }

        private void PublishToDatabase(RecorderEndpoint endpoint)
        {
            var repository = repositoryFactory();
            var row = repository.SelectWhere(new { endpoint.MachineName }).FirstOrDefault() ?? new Recorder();
            row.MachineName = endpoint.MachineName;
            row.Address = endpoint.Address;
            row.Port = endpoint.Port;
            row.CertificateHash = endpoint.CertificateHash;
            row.EncryptedAccessKey = CameraPasswordCryptor.PasswordEncrypt(endpoint.AccessKey);
            row.LastSeen = endpoint.LastSeenUtc;
            row.Version = typeof(RecorderRegistration).Assembly.GetName().Version?.ToString();
            if (row.Id == 0)
            {
                repository.Insert(row);
            }
            else
            {
                repository.Update(row);
            }
        }

        internal static void WriteFile(RecorderEndpoint endpoint, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var stored = new StoredEndpoint
            {
                MachineName = endpoint.MachineName,
                Address = endpoint.Address,
                Port = endpoint.Port,
                CertificateHash = endpoint.CertificateHash,
                EncryptedAccessKey = CameraPasswordCryptor.PasswordEncrypt(endpoint.AccessKey),
                LastSeenUtc = endpoint.LastSeenUtc
            };
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(stored));
            File.Move(temporary, path, true);
        }

        /// <summary>Null when there is no file or it cannot be read.</summary>
        internal static RecorderEndpoint ReadFile(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                var stored = JsonSerializer.Deserialize<StoredEndpoint>(File.ReadAllText(path));
                return stored == null ? null : new RecorderEndpoint
                {
                    MachineName = stored.MachineName,
                    Address = stored.Address,
                    Port = stored.Port,
                    CertificateHash = stored.CertificateHash,
                    AccessKey = CameraPasswordCryptor.PasswordDecrypt(stored.EncryptedAccessKey),
                    LastSeenUtc = stored.LastSeenUtc
                };
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException)
            {
                return null;
            }
        }

        internal static RecorderEndpoint FromRow(Recorder row)
        {
            return new RecorderEndpoint
            {
                MachineName = row.MachineName,
                Address = row.Address,
                Port = row.Port,
                CertificateHash = row.CertificateHash,
                AccessKey = CameraPasswordCryptor.PasswordDecrypt(row.EncryptedAccessKey),
                LastSeenUtc = DateTime.SpecifyKind(row.LastSeen, DateTimeKind.Utc)
            };
        }

        private sealed class StoredEndpoint
        {
            public string MachineName { get; set; }

            public string Address { get; set; }

            public int Port { get; set; }

            public string CertificateHash { get; set; }

            public string EncryptedAccessKey { get; set; }

            public DateTime LastSeenUtc { get; set; }
        }
    }
}
