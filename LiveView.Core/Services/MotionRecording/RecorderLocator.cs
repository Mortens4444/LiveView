using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Repositories;
using Database.Repositories.InMemory;
using Database.Services;
using LiveView.Recording;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.MotionRecording
{
    /// <summary>
    /// Finds the recorder service and tells the camera windows how to watch a camera through it. The recorder is the one of the RecorderUrl general option
    /// (a recorder on another computer, e.g. on Linux), or, when that is empty, the one of this computer (its registration file).
    /// Only the cameras of the recorder's settings (recorder.json) are watched through it; every other camera is watched directly, as without a recorder.
    /// </summary>
    public sealed class RecorderLocator
    {
        /// <summary>A recorder of this computer whose registration is older than this is not running (it writes the file every 30 seconds).</summary>
        public static readonly TimeSpan AliveWindow = TimeSpan.FromSeconds(90);

        private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(10);

        /// <summary>A camera window waits this long for the camera list of the recorder before it connects to the camera directly.</summary>
        private static readonly TimeSpan CameraListTimeout = TimeSpan.FromSeconds(2);

        private static readonly Lazy<RecorderLocator> DefaultLocator = new Lazy<RecorderLocator>(() => new RecorderLocator(ReadRecorderUrlOption));

        private readonly Func<string> recorderUrlProvider;
        private readonly string registrationFile;
        private readonly object sync = new object();
        private RecorderEndpoint cachedEndpoint;
        private DateTime endpointCachedAt = DateTime.MinValue;
        private HashSet<int> cachedCameraIds;
        private DateTime cameraIdsCachedAt = DateTime.MinValue;

        /// <param name="recorderUrlProvider">The connection URL of a recorder on another computer, or empty; null: only the recorder of this computer.</param>
        /// <param name="registrationFile">The registration file of the recorder of this computer; null: <see cref="RecorderRegistrationFile.DefaultPath"/>.</param>
        public RecorderLocator(Func<string> recorderUrlProvider, string registrationFile = null)
        {
            this.recorderUrlProvider = recorderUrlProvider;
            this.registrationFile = registrationFile ?? RecorderRegistrationFile.DefaultPath;
        }

        /// <summary>The locator of this process. Call it after the storage was chosen (DatabaseInitializer): the RecorderUrl option is read from there.</summary>
        public static RecorderLocator Default => DefaultLocator.Value;

        /// <summary>The recorder to use, or null when none is set and none runs on this computer.</summary>
        public RecorderEndpoint Find()
        {
            lock (sync)
            {
                if (DateTime.UtcNow - endpointCachedAt < CacheDuration)
                {
                    return cachedEndpoint;
                }

                cachedEndpoint = FindNow();
                endpointCachedAt = DateTime.UtcNow;
                return cachedEndpoint;
            }
        }

        /// <summary>
        /// How to watch <paramref name="camera"/> through the recorder; null when there is no recorder, or the recorder does not serve this camera
        /// (it is not in its recorder.json, or the recorder does not answer): then the window connects to the camera itself.
        /// </summary>
        public RecorderStreamSource GetStreamSource(Camera camera)
        {
            if (camera == null || !CameraStreamReader.IsMjpegStream(CameraUrl.Resolve(camera.StreamUrl, camera)))
            {
                return null;
            }

            var endpoint = Find();
            if (endpoint == null || !GetCameraIds(endpoint).Contains(camera.Id))
            {
                return null;
            }

            return CreateStreamSource(endpoint, camera.Id, false);
        }

        /// <summary>The stream of a camera that the recorder listed in its status (<see cref="GetStatusAsync(CancellationToken)"/>); null when there is no recorder any more.</summary>
        /// <param name="replay">It starts with the images of the last seconds; only when the recorder can do it (<see cref="RecorderStatus.CanReplay"/>).</param>
        public RecorderStreamSource GetStreamSource(int servedCameraId, bool replay)
        {
            var endpoint = Find();
            return endpoint == null ? null : CreateStreamSource(endpoint, servedCameraId, replay);
        }

        private static RecorderStreamSource CreateStreamSource(RecorderEndpoint endpoint, int cameraId, bool replay)
        {
            return new RecorderStreamSource
            {
                Url = $"{endpoint.BaseUrl}camera/{cameraId}{(replay ? "/replay" : String.Empty)}",
                LiveUrl = $"{endpoint.BaseUrl}camera/{cameraId}",
                Username = CameraStreamServer.UserName,
                Password = endpoint.AccessKey,
                CertificateHash = endpoint.CertificateHash,
                Recorder = endpoint
            };
        }

        /// <summary>The state of the recorder, or null when there is none or it does not answer.</summary>
        public async Task<RecorderStatus> GetStatusAsync(CancellationToken cancellationToken = default)
        {
            var endpoint = Find();
            return endpoint == null ? null : await GetStatusAsync(endpoint, RecorderHttpClient.DefaultTimeout, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Turns the recording of a camera on or off in the settings of the recorder. Returns null, or the reason why it cannot be done.</summary>
        public async Task<string> ChangeCameraAsync(int cameraId, RecorderCameraSettings settings, CancellationToken cancellationToken = default)
        {
            var endpoint = Find();
            if (endpoint == null)
            {
                return "The recorder service does not run.";
            }

            try
            {
                using (var client = RecorderHttpClient.Create(endpoint))
                using (var content = new StringContent(JsonSerializer.Serialize(settings), Encoding.UTF8, "application/json"))
                using (var response = await client.PutAsync($"{endpoint.BaseUrl}camera/{cameraId}/settings", content, cancellationToken).ConfigureAwait(false))
                {
                    if (response.IsSuccessStatusCode)
                    {
                        lock (sync)
                        {
                            // The recorder may serve one more camera now.
                            cachedCameraIds = null;
                        }

                        return null;
                    }

                    return response.StatusCode == HttpStatusCode.Conflict
                        ? await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)
                        : $"The recorder service refused it: {(int)response.StatusCode} {response.ReasonPhrase}.";
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                return ex.Message;
            }
        }

        private static async Task<RecorderStatus> GetStatusAsync(RecorderEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            try
            {
                using (var client = RecorderHttpClient.Create(endpoint, timeout))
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

        /// <summary>The cameras the recorder serves (cached for a while); empty when it does not answer.</summary>
        private HashSet<int> GetCameraIds(RecorderEndpoint endpoint)
        {
            lock (sync)
            {
                if (cachedCameraIds != null && DateTime.UtcNow - cameraIdsCachedAt < CacheDuration)
                {
                    return cachedCameraIds;
                }
            }

            // Not on the thread of the caller (a window): the HTTP client continues on the thread pool.
            var status = Task.Run(() => GetStatusAsync(endpoint, CameraListTimeout, CancellationToken.None)).GetAwaiter().GetResult();
            var ids = new HashSet<int>(status?.Cameras.Select(item => item.Id) ?? Enumerable.Empty<int>());
            lock (sync)
            {
                cachedCameraIds = ids;
                cameraIdsCachedAt = DateTime.UtcNow;
            }

            return ids;
        }

        private RecorderEndpoint FindNow()
        {
            var url = recorderUrlProvider?.Invoke();
            if (!String.IsNullOrWhiteSpace(url))
            {
                // A wrong URL is not guessed around: the windows connect to the cameras directly.
                return RecorderEndpoint.TryParseConnectionUrl(url, out var configured) ? configured : null;
            }

            var local = RecorderRegistrationFile.Read(registrationFile);
            return local != null && DateTime.UtcNow - local.LastSeenUtc < AliveWindow ? ForThisComputer(local) : null;
        }

        /// <summary>The recorder of this computer is reached through localhost: no name resolution, no network adapter in between.</summary>
        private static RecorderEndpoint ForThisComputer(RecorderEndpoint endpoint)
        {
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

        private static string ReadRecorderUrlOption()
        {
            try
            {
                IGeneralOptionsRepository repository = DatabaseInitializer.IsInMemoryStorage ? new InMemoryGeneralOptionsRepository() : new GeneralOptionsRepository();
                return repository.Get(Setting.RecorderUrl, String.Empty);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                // No database: the recorder of this computer.
                return String.Empty;
            }
        }
    }

    /// <summary>The stream of a camera through the recorder.</summary>
    public sealed class RecorderStreamSource
    {
        public string Url { get; set; }

        /// <summary>The same stream without the images of the last seconds at its start.</summary>
        public string LiveUrl { get; set; }

        public string Username { get; set; }

        public string Password { get; set; }

        /// <summary>The only certificate to accept, see MortoGraphyWindow.ServerCertificateHash.</summary>
        public string CertificateHash { get; set; }

        public RecorderEndpoint Recorder { get; set; }
    }
}
