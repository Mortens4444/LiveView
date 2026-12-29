using LiveView.Agent.Maui.Interfaces;

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// Opens the cameras that are watched one after the other, because phones usually cannot open two at the same time. When only one is watched,
    /// it stays open. It runs on the UI thread, like everything else that uses the cameras.
    /// </summary>
    public sealed class CameraSwitcher
    {
        private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);
        private static readonly TimeSpan TurnLength = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);

        private readonly IReadOnlyList<CameraFeed> feeds;
        private readonly Action<string> log;
        private readonly Dictionary<CameraFeed, long> retryAt = new();

        /// <summary>
        /// Never disposed: without CancelAfter() it holds nothing that needs disposing.
        /// </summary>
        private readonly CancellationTokenSource cancellationTokenSource = new();

        private IPhoneCameraDevice device;
        private IPhoneCameraDevice nextDevice;
        private CameraFeed current;
        private long openedAt;
        private Task running = Task.CompletedTask;

        /// <param name="device">It has the camera of the first one of <paramref name="feeds"/> open already.</param>
        public CameraSwitcher(IPhoneCameraDevice device, IReadOnlyList<CameraFeed> feeds, Action<string> log)
        {
            this.device = device;
            nextDevice = device;
            this.feeds = feeds;
            this.log = log;
            current = feeds[0];
        }

        public void Start()
        {
            SetOpen(current);
            running = RunAsync(cancellationTokenSource.Token);
        }

        /// <summary>
        /// The pictures come from another device from now on, LiveView does not notice it.
        /// </summary>
        public void Use(IPhoneCameraDevice device)
        {
            nextDevice = device;
        }

        /// <summary>
        /// Closes the camera. One that is just being opened cannot be stopped, so it ends only when that is done.
        /// </summary>
        public Task StopAsync()
        {
            cancellationTokenSource.Cancel();
            return running;
        }

        private async Task RunAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(PollInterval, token);
                    if (device != nextDevice)
                    {
                        await ChangeDeviceAsync();
                    }
                    else if (device.IsLost)
                    {
                        current.Close();
                        await device.CloseAsync();
                        OnFailed(current, "the phone took it away");
                    }
                    else if (GetNext() is CameraFeed next)
                    {
                        await OpenAsync(next);
                    }
                    else if (device.ClosesUnwatched && current.IsOpen && !current.IsWatched)
                    {
                        current.Close();
                        await device.CloseAsync();
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    OnFailed(current, ex.Message);
                }
            }

            current.Close();
            await device.CloseAsync();
        }

        private async Task ChangeDeviceAsync()
        {
            current.Close();
            try
            {
                await device.CloseAsync();
            }
            finally
            {
                device = nextDevice;
                retryAt.Clear();
            }

            if (!device.ClosesUnwatched)
            {
                await OpenAsync(current);
            }
        }

        /// <returns>Null when the open camera stays.</returns>
        private CameraFeed? GetNext()
        {
            var now = Environment.TickCount64;
            var start = IndexOfCurrent();
            var next = Enumerable.Range(1, feeds.Count)
                .Select(step => feeds[(start + step) % feeds.Count])
                .FirstOrDefault(feed => feed.IsWatched && retryAt.GetValueOrDefault(feed) <= now);
            var isTurnOver = !current.IsOpen || !current.IsWatched || now - openedAt >= TurnLength.TotalMilliseconds;
            return isTurnOver && !(next == current && current.IsOpen) ? next : null;
        }

        private int IndexOfCurrent()
        {
            var index = 0;
            while (feeds[index] != current)
            {
                index++;
            }

            return index;
        }

        private async Task OpenAsync(CameraFeed feed)
        {
            current.Close();
            current = feed;
            if (await device.OpenAsync(feed.Camera) is string error)
            {
                OnFailed(feed, error);
                return;
            }

            retryAt.Remove(feed);
            SetOpen(feed);
        }

        private void SetOpen(CameraFeed feed)
        {
            openedAt = Environment.TickCount64;
            feed.Open(device);
        }

        private void OnFailed(CameraFeed feed, string reason)
        {
            // The next tries are not logged.
            if (retryAt.TryAdd(feed, 0))
            {
                log($"The camera '{feed.Camera.Name}' cannot be opened: {reason}");
            }

            retryAt[feed] = Environment.TickCount64 + (long)RetryDelay.TotalMilliseconds;
        }
    }
}
