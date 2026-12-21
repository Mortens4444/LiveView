using Database.Interfaces;
using Database.Models;
using Database.Repositories;
using Database.Services;
using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Finds the running recorder service (in the Recorders table, or in the registration file of this computer) and tells the camera windows
    /// how to watch a camera through it. When no recorder runs, the windows connect to the cameras as before.
    /// </summary>
    public sealed class RecorderLocator
    {
        /// <summary>A recorder whose last sign of life is older than this is not running (it refreshes it every 30 seconds).</summary>
        public static readonly TimeSpan AliveWindow = TimeSpan.FromSeconds(90);

        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

        private static readonly Lazy<RecorderLocator> DefaultLocator = new Lazy<RecorderLocator>(() =>
            new RecorderLocator(DatabaseInitializer.IsInMemoryStorage ? (Func<IRecorderRepository>)null : () => new RecorderRepository()));

        private readonly Func<IRecorderRepository> repositoryFactory;
        private readonly string registrationFile;
        private readonly object sync = new object();
        private RecorderEndpoint cached;
        private DateTime cachedAt = DateTime.MinValue;

        /// <param name="repositoryFactory">Null: only the registration file is read (no database).</param>
        public RecorderLocator(Func<IRecorderRepository> repositoryFactory, string registrationFile = null)
        {
            this.repositoryFactory = repositoryFactory;
            this.registrationFile = registrationFile ?? RecorderRegistration.FilePath;
        }

        /// <summary>
        /// The locator of this process: the Recorders table of the database, or, in in-memory mode, the registration file of this computer.
        /// Call it after the storage was chosen (DatabaseInitializer).
        /// </summary>
        public static RecorderLocator Default => DefaultLocator.Value;

        /// <summary>The running recorder, or null. The newest one when several are registered.</summary>
        public RecorderEndpoint Find()
        {
            lock (sync)
            {
                if (DateTime.UtcNow - cachedAt < CacheDuration)
                {
                    return cached;
                }

                cached = ForThisComputer(FindNow());
                cachedAt = DateTime.UtcNow;
                return cached;
            }
        }

        /// <summary>How to watch <paramref name="camera"/> through the recorder; null when no recorder runs or it cannot serve the camera.</summary>
        public RecorderStreamSource GetStreamSource(Camera camera)
        {
            if (camera == null || !CameraStreamReader.IsMjpegStream(camera))
            {
                return null;
            }

            var endpoint = Find();
            return endpoint == null ? null : new RecorderStreamSource
            {
                Url = $"{endpoint.BaseUrl}camera/{camera.Id}",
                Username = CameraStreamServer.UserName,
                Password = endpoint.AccessKey,
                CertificateHash = endpoint.CertificateHash,
                Recorder = endpoint
            };
        }

        /// <summary>Asks the recorder to read the cameras and the settings again (e.g. after a camera was saved). Does not wait for it.</summary>
        public void RequestReload()
        {
            var endpoint = Find();
            if (endpoint == null)
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    using (var client = CreateHttpClient(endpoint))
                    using (var response = await client.PostAsync($"{endpoint.BaseUrl}reload", new ByteArrayContent(Array.Empty<byte>())).ConfigureAwait(false))
                    {
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
                {
                    // The recorder checks the cameras by itself every 30 seconds too.
                }
            });
        }

        /// <summary>The state of the recorder, or null when it does not run or does not answer.</summary>
        public async Task<RecorderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
        {
            var endpoint = Find();
            if (endpoint == null)
            {
                return null;
            }

            try
            {
                using (var client = CreateHttpClient(endpoint))
                {
                    var json = await client.GetStringAsync($"{endpoint.BaseUrl}status", cancellationToken).ConfigureAwait(false);
                    return JsonSerializer.Deserialize<RecorderStatus>(json);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is JsonException)
            {
                return null;
            }
        }

        /// <summary>An HTTP client that accepts only the certificate of the recorder and authenticates with its access key.</summary>
        public static HttpClient CreateHttpClient(RecorderEndpoint endpoint)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException(nameof(endpoint));
            }

            var handler = new SocketsHttpHandler
            {
                SslOptions = new SslClientAuthenticationOptions
                {
                    // Every connection shows the certificate again: a resumed session would skip the pinning.
                    AllowTlsResume = false,
                    RemoteCertificateValidationCallback = (sender, certificate, chain, errors) =>
                        certificate != null && String.Equals(CameraStreamServer.GetCertificateHash(certificate), endpoint.CertificateHash, StringComparison.OrdinalIgnoreCase)
                }
            };
            var client = new HttpClient(handler, true) { Timeout = RequestTimeout };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{CameraStreamServer.UserName}:{endpoint.AccessKey}")));
            return client;
        }

        /// <summary>A recorder on this computer is reached through localhost: no name resolution, no network adapter in between.</summary>
        private static RecorderEndpoint ForThisComputer(RecorderEndpoint endpoint)
        {
            if (endpoint == null || !String.Equals(endpoint.MachineName, Environment.MachineName, StringComparison.OrdinalIgnoreCase))
            {
                return endpoint;
            }

            return new RecorderEndpoint
            {
                MachineName = endpoint.MachineName,
                Address = "localhost",
                Port = endpoint.Port,
                CertificateHash = endpoint.CertificateHash,
                AccessKey = endpoint.AccessKey,
                LastSeenUtc = endpoint.LastSeenUtc
            };
        }

        private RecorderEndpoint FindNow()
        {
            var now = DateTime.UtcNow;
            if (repositoryFactory != null)
            {
                try
                {
                    var newest = repositoryFactory().SelectAll()
                        .Select(RecorderRegistration.FromRow)
                        .Where(endpoint => now - endpoint.LastSeenUtc < AliveWindow)
                        .OrderByDescending(endpoint => endpoint.LastSeenUtc)
                        .FirstOrDefault();
                    if (newest != null)
                    {
                        return newest;
                    }
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    // No database: the file is checked.
                }
            }

            var fromFile = RecorderRegistration.ReadFile(registrationFile);
            return fromFile != null && now - fromFile.LastSeenUtc < AliveWindow ? fromFile : null;
        }
    }

    /// <summary>The stream of a camera through the recorder.</summary>
    public sealed class RecorderStreamSource
    {
        public string Url { get; set; }

        public string Username { get; set; }

        public string Password { get; set; }

        /// <summary>The only certificate to accept, see MortoGraphyWindow.ServerCertificateHash.</summary>
        public string CertificateHash { get; set; }

        public RecorderEndpoint Recorder { get; set; }
    }
}
