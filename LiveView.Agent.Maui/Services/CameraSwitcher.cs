using Camera.MAUI;

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// Opens the cameras that are watched one after the other, because phones usually cannot open two at the same time. When only one is watched,
    /// it stays open. It runs on the UI thread, like everything else that uses the camera view.
    /// </summary>
    public sealed class CameraSwitcher
    {
        private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);
        private static readonly TimeSpan TurnLength = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan PictureTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan LastPictureDelay = TimeSpan.FromMilliseconds(100);

        /// <summary>
        /// The first pictures of a camera are too dark or too bright.
        /// </summary>
        private static readonly TimeSpan ExposureDelay = TimeSpan.FromMilliseconds(500);

        private readonly CameraView cameraView;
        private readonly Size pictureSize;
        private readonly IReadOnlyList<CameraFeed> feeds;
        private readonly Action<string> log;
        private readonly Dictionary<CameraFeed, long> retryAt = new();

        /// <summary>
        /// Never disposed: without CancelAfter() it holds nothing that needs disposing.
        /// </summary>
        private readonly CancellationTokenSource cancellationTokenSource = new();

        private CameraFeed current;
        private long openedAt;
        private Task running = Task.CompletedTask;

        /// <param name="feeds">The camera of the first one is open already.</param>
        public CameraSwitcher(CameraView cameraView, Size pictureSize, IReadOnlyList<CameraFeed> feeds, Action<string> log)
        {
            this.cameraView = cameraView;
            this.pictureSize = pictureSize;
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
        /// A camera that is just being opened cannot be stopped, so it ends only when that is done.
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
                    if (GetNext() is CameraFeed next)
                    {
                        await OpenAsync(next);
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    OnFailed(current, ex.Message);
                }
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
            current.IsOpen = false;
            current = feed;
            await cameraView.StopCameraAsync();

            // The view shows the last picture of the old camera until the first one of the new camera arrives.
            await Task.Delay(LastPictureDelay);
            var oldPicture = CameraViewImageSource.GetPictureTime(cameraView);
            cameraView.Camera = feed.Camera.Info;
            var result = await cameraView.StartCameraAsync(pictureSize);
            if (result != CameraResult.Success)
            {
                OnFailed(feed, result.ToString());
                return;
            }

            var startedAt = Environment.TickCount64;
            while (CameraViewImageSource.GetPictureTime(cameraView) == oldPicture)
            {
                if (Environment.TickCount64 - startedAt >= PictureTimeout.TotalMilliseconds)
                {
                    OnFailed(feed, "it sends no picture");
                    return;
                }

                await Task.Delay(LastPictureDelay);
            }

            await Task.Delay(ExposureDelay);
            retryAt.Remove(feed);
            SetOpen(feed);
        }

        private void SetOpen(CameraFeed feed)
        {
            openedAt = Environment.TickCount64;
            feed.IsOpen = true;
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
