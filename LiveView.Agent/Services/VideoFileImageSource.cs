using Mtf.Network.Interfaces;
using OpenCvSharp;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Agent.Services
{
    /// <summary>Plays a video file over and over at its own speed, whatever often its images are asked for. It stands still while nobody watches it.</summary>
    public sealed class VideoFileImageSource : IImageSource, IDisposable
    {
        private const double DefaultFps = 25;
        private const int JpegQuality = 90;

        /// <summary>After a longer pause (nobody watched it, or the computer is too slow) it goes on where it stopped.</summary>
        private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(1);

        private readonly object sync = new object();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly string path;
        private VideoCapture video;
        private TimeSpan frameTime;
        private TimeSpan nextFrameAt;
        private byte[] image;
        private bool disposed;

        public VideoFileImageSource(string path)
        {
            this.path = path;
        }

        /// <summary>Wider images are made smaller. Zero: they are not.</summary>
        public int MaxWidth { get; set; }

        /// <summary>
        /// For an ImageCaptureServer: it asks for the images even when nobody watches them, and stops for good after a few errors.
        /// So there is no image then, and none (instead of an error) while the file cannot be read, e.g. its drive is not connected. Null: every image is needed.
        /// </summary>
        public Func<bool> IsWatched { get; set; }

        public Task<byte[]> CaptureAsync(CancellationToken token)
        {
            if (IsWatched?.Invoke() == false)
            {
                return Task.FromResult<byte[]>(null);
            }

            try
            {
                return Task.FromResult(GetImage());
            }
            catch (Exception ex) when (IsWatched != null && (ex is IOException || ex is InvalidDataException))
            {
                return Task.FromResult<byte[]>(null);
            }
        }

        private byte[] GetImage()
        {
            lock (sync)
            {
                if (disposed)
                {
                    return null;
                }

                Open();
                var now = clock.Elapsed;
                if (image != null && now < nextFrameAt)
                {
                    return image;
                }

                if (now - nextFrameAt > MaxDelay)
                {
                    nextFrameAt = now;
                }
                do
                {
                    Step();
                    nextFrameAt += frameTime;
                }
                while (nextFrameAt <= now);

                using (var frame = new Mat())
                {
                    if (!video.Retrieve(frame) || frame.Empty())
                    {
                        throw new InvalidDataException($"The video file {path} has an image that cannot be read.");
                    }
                    if (MaxWidth > 0 && frame.Width > MaxWidth)
                    {
                        Cv2.Resize(frame, frame, new Size(MaxWidth, (int)Math.Round((double)frame.Height * MaxWidth / frame.Width)), 0, 0, InterpolationFlags.Area);
                    }
                    image = frame.ToBytes(".jpg", new ImageEncodingParam(ImwriteFlags.JpegQuality, JpegQuality));
                }
                return image;
            }
        }

        public void Dispose()
        {
            lock (sync)
            {
                disposed = true;
                video?.Dispose();
            }
        }

        private void Open()
        {
            if (video != null)
            {
                return;
            }

            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"The video file {path} does not exist.");
            }

            var opened = new VideoCapture(path);
            if (!opened.IsOpened())
            {
                opened.Dispose();
                throw new IOException($"The video file {path} cannot be opened.");
            }

            video = opened;
            frameTime = TimeSpan.FromSeconds(1 / (opened.Fps > 0 ? opened.Fps : DefaultFps));
        }

        /// <summary>Goes to the next image, after the last one to the first one.</summary>
        private void Step()
        {
            if (video.Grab())
            {
                return;
            }

            video.PosFrames = 0;
            if (!video.Grab())
            {
                // Some formats cannot go back.
                video.Dispose();
                video = null;
                Open();
                if (!video.Grab())
                {
                    throw new InvalidDataException($"The video file {path} has no image.");
                }
            }
        }
    }
}
