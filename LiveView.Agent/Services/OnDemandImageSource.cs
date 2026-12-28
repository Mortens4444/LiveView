using Microsoft.Extensions.Logging;
using Mtf.Network.Interfaces;
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Agent.Services
{
    /// <summary>
    /// The images of a device for an ImageCaptureServer, which asks for them even when nobody watches them, and stops for good after a few errors.
    /// The device is open only while somebody watches it: the light of a webcam is off otherwise, and other programs can use it.
    /// </summary>
    public sealed class OnDemandImageSource : IImageSource, IDisposable
    {
        private readonly object sync = new object();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly ICaptureDevice device;
        private readonly ILogger logger;
        private TimeSpan lastWatched;
        private TimeSpan lastImage;
        private TimeSpan nextOpening;
        private bool isOpen;
        private bool failing;
        private bool disposed;

        /// <param name="device">It is disposed with the image source.</param>
        public OnDemandImageSource(ICaptureDevice device, ILogger logger)
        {
            this.device = device;
            this.logger = logger;
        }

        /// <summary>Nobody watches it until this is set.</summary>
        public Func<bool> IsWatched { get; set; } = () => false;

        /// <summary>It stays open for so long after the last watcher has left: a window may only connect again.</summary>
        public TimeSpan CloseDelay { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>A device that cannot be opened is tried again after this. One that sends no image for so long is opened again.</summary>
        public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(5);

        public Task<byte[]> CaptureAsync(CancellationToken token)
        {
            lock (sync)
            {
                return Task.FromResult(disposed ? null : GetImage());
            }
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (!disposed)
                {
                    disposed = true;
                    device.Dispose();
                }
            }
        }

        private byte[] GetImage()
        {
            if (!IsWatched())
            {
                if (isOpen && clock.Elapsed - lastWatched >= CloseDelay)
                {
                    Close();
                    logger.LogInformation("Video source {VideoSource} is closed, nobody watches it.", device.Name);
                }

                return null;
            }

            lastWatched = clock.Elapsed;
            if (!isOpen && !Open())
            {
                return null;
            }

            var image = device.Read();
            if (image != null)
            {
                lastImage = clock.Elapsed;
                failing = false;
            }
            else if (clock.Elapsed - lastImage >= RetryDelay)
            {
                Close();
                OnFailed("sends no image");
            }

            return image;
        }

        private bool Open()
        {
            if (clock.Elapsed < nextOpening)
            {
                return false;
            }

            isOpen = device.Open();
            if (!isOpen)
            {
                nextOpening = clock.Elapsed + RetryDelay;
                OnFailed("cannot be opened");
                return false;
            }

            lastImage = clock.Elapsed;
            if (!failing)
            {
                logger.LogInformation("Video source {VideoSource} is opened, somebody watches it.", device.Name);
            }

            return true;
        }

        private void Close()
        {
            isOpen = false;
            device.Close();
        }

        /// <summary>Logged once, not at every try.</summary>
        private void OnFailed(string reason)
        {
            if (!failing)
            {
                failing = true;
                logger.LogWarning("Video source {VideoSource} {Reason}, it is tried again every {Delay} s while somebody watches it.", device.Name, reason, RetryDelay.TotalSeconds);
            }
        }
    }
}
