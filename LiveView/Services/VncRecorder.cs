using LiveView.Recording;
using Mtf.Network.Services;
using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Services
{
    /// <summary>
    /// Records the pictures of a remote screen into AVI files. It continues in a new file when the size of the screen changes (an AVI has one picture size),
    /// or when the file becomes too big. The first file is made by the first picture. The sound of the remote computer is in them too when its agent shares it.
    /// </summary>
    public sealed class VncRecorder : IDisposable
    {
        private readonly object sync = new object();
        private readonly string folder;
        private readonly string name;
        private readonly Func<DateTime> clock;
        private readonly CancellationTokenSource soundCancellation = new CancellationTokenSource();
        private bool hasSound;
        private MjpegAviWriter video;
        private DateTime? startTime;
        private DateTime lastTime;
        private bool disposed;

        /// <param name="folder">It is made when it does not exist.</param>
        /// <param name="name">The files are called this with the time of their first picture, e.g. the name of the remote computer.</param>
        public VncRecorder(string folder, string name, Func<DateTime> clock = null)
        {
            this.folder = folder ?? throw new ArgumentNullException(nameof(folder));
            this.name = String.Join("_", (name ?? throw new ArgumentNullException(nameof(name))).Split(Path.GetInvalidFileNameChars()));
            this.clock = clock ?? (() => DateTime.Now);
        }

        public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "LiveView");

        /// <summary>The file it writes, or wrote at last. Null before the first picture.</summary>
        public string FilePath { get; private set; }

        /// <summary>From the first picture to the last one.</summary>
        public TimeSpan Duration
        {
            get
            {
                lock (sync)
                {
                    return startTime.HasValue ? lastTime - startTime.Value : TimeSpan.Zero;
                }
            }
        }

        /// <summary>Call it before the first picture. A connection that is lost, or cannot be made, does not disturb the recording of the pictures.</summary>
        /// <param name="createReader">Makes the reader of the sound, which gives the pieces to its parameter.</param>
        public void RecordSound(Func<Action<byte[], TimeSpan>, ScreenSoundReader> createReader)
        {
            if (createReader == null)
            {
                throw new ArgumentNullException(nameof(createReader));
            }

            hasSound = true;
            var reader = createReader(WriteSound);
            var token = soundCancellation.Token;
            _ = Task.Run(() => reader.RunAsync(token));
        }

        /// <summary>
        /// Writes the picture on the thread of the caller. After <see cref="Dispose"/> it does nothing. When it throws (e.g. the disk is full), the pictures
        /// written until then are kept: <see cref="Dispose"/> finishes the file.
        /// </summary>
        public void Write(Image picture)
        {
            var time = clock();
            var jpeg = ImageUtils.ImageToJpeg(picture);
            lock (sync)
            {
                if (disposed)
                {
                    return;
                }

                if (video != null && (video.Length >= CameraMotionRecorder.MaxVideoBytes || !video.Accepts(jpeg)))
                {
                    video.Dispose();
                    video = null;
                }

                if (video == null)
                {
                    _ = Directory.CreateDirectory(folder);
                    var path = Path.Combine(folder, $"{name} {time.ToString("yyyy-MM-dd HH-mm-ss.fff", CultureInfo.InvariantCulture)}.avi");
                    video = new MjpegAviWriter(path, hasSound ? ScreenSoundReader.SampleRate : 0);
                    FilePath = path;
                }

                video.WriteFrame(jpeg, time);
                startTime = startTime ?? time;
                lastTime = time;
            }
        }

        private void WriteSound(byte[] samples, TimeSpan late)
        {
            var time = clock() - late;
            lock (sync)
            {
                try
                {
                    if (!disposed)
                    {
                        video?.WriteSound(samples, time);
                    }
                }
                catch (IOException)
                {
                    // E.g. the disk is full: the next picture cannot be written either, and that ends the recording.
                }
            }
        }

        /// <summary>Finishes the file. When it throws, it can be called again.</summary>
        public void Dispose()
        {
            soundCancellation.Cancel();
            lock (sync)
            {
                disposed = true;
                video?.Dispose();
            }
        }
    }
}
