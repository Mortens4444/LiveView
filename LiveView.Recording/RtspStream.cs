using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Recording
{
    /// <summary>
    /// Reads the RTSP stream of a camera with ffmpeg, which changes its video (H.264, H.265...) to JPEG images: the motion detection, the videos and the camera windows use those.
    /// On Windows ffmpeg.exe is installed next to the recorder, elsewhere the ffmpeg of the system is used.
    /// </summary>
    public static class RtspStream
    {
        /// <summary>A camera sends more and bigger images, but as JPEG they need several times the space of its video.</summary>
        public const int ImagesPerSecond = 10;
        public const int MaxWidth = 1920;

        /// <summary>
        /// The filter of ffmpeg that leaves out the images before the first whole one: they are grey, and would look like motion.
        /// After 12 seconds they are let through, because some cameras never send a whole one.
        /// </summary>
        public const string WholeImagesFilter = "select='key+gt(selected_n,0)+gte(t,12)'";

        public const string WindowsProgram = "ffmpeg.exe";

        /// <summary>ffmpeg examines the stream first, then it waits for a whole image: some cameras send one only every 10 seconds.</summary>
        public static readonly TimeSpan FirstImageTimeout = TimeSpan.FromSeconds(30);

        /// <summary>E.g. "[rtsp @ 0001] method DESCRIBE failed: 401 Unauthorized".</summary>
        private static readonly Regex RefusedRequest = new Regex(@"method [A-Z_]+ failed: (\d{3}[\w ]*)", RegexOptions.CultureInvariant);

        public static bool IsRtsp(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == "rtsp" || uri.Scheme == "rtsps");
        }

        /// <summary>The ffmpeg that reads the camera. Its arguments hold the password: on Windows only the administrators see those of a service.</summary>
        /// <exception cref="IOException">It is not installed.</exception>
        public static ProcessStartInfo CreateStartInfo(RecorderCamera camera)
        {
            return CreateStartInfo(camera, AppContext.BaseDirectory);
        }

        /// <param name="windowsFolder">The folder of ffmpeg.exe on Windows: next to the recorder, unless another program reads the camera.</param>
        /// <exception cref="IOException">It is not installed.</exception>
        public static ProcessStartInfo CreateStartInfo(RecorderCamera camera, string windowsFolder)
        {
            var program = "ffmpeg";
            if (OperatingSystem.IsWindows())
            {
                // Only this one: a service must not run a program that is found somewhere else.
                program = Path.Combine(windowsFolder, WindowsProgram);
                if (!File.Exists(program))
                {
                    throw new IOException($"{WindowsProgram} is missing from {windowsFolder}");
                }
            }

            var result = new ProcessStartInfo(program);
            var filter = String.Create(CultureInfo.InvariantCulture, $"{WholeImagesFilter},fps={ImagesPerSecond},scale=w='min({MaxWidth},iw)':h=-2");
            // TCP: over UDP a Wi-Fi camera loses pieces of its images. Every thread of the decoder keeps several big images in the memory, and two are fast enough.
            foreach (var argument in new[]
            {
                "-nostdin", "-loglevel", "error", "-rtsp_transport", "tcp", "-threads", "2", "-i", GetUrl(camera),
                "-an", "-vf", filter, "-f", "image2pipe", "-c:v", "mjpeg", "-threads", "2", "-q:v", "5", "pipe:1"
            })
            {
                result.ArgumentList.Add(argument);
            }

            return result;
        }

        /// <summary>The URL with the username and the password of the camera, when it has none in it.</summary>
        public static string GetUrl(RecorderCamera camera)
        {
            var url = camera.Url.Trim();
            if (String.IsNullOrEmpty(camera.UserName) || new Uri(url).UserInfo.Length > 0)
            {
                return url;
            }

            var host = url.IndexOf("://", StringComparison.Ordinal) + 3;
            return url.Insert(host, $"{Uri.EscapeDataString(camera.UserName)}:{Uri.EscapeDataString(camera.Password ?? String.Empty)}@");
        }

        /// <summary>Passes the images on until the stream is lost (then it throws an exception) or the cancellation.</summary>
        /// <exception cref="UnauthorizedAccessException">The camera refused the login: it must not be tried again and again, many cameras lock themselves.</exception>
        /// <exception cref="IOException">The stream is lost.</exception>
        /// <exception cref="OperationCanceledException">It was cancelled, or the camera does not send images.</exception>
        public static async Task ReadAsync(ProcessStartInfo startInfo, Action<byte[]> imageArrived, CancellationToken cancellationToken)
        {
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;
            using (var process = new Process { StartInfo = startInfo })
            using (var watchdog = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                // Only this part of the messages is used: others hold the URL with the password.
                string refusal = null;
                process.ErrorDataReceived += (sender, e) =>
                {
                    var match = RefusedRequest.Match(e.Data ?? String.Empty);
                    refusal = match.Success ? match.Groups[1].Value.Trim() : refusal;
                };

                try
                {
                    _ = process.Start();
                }
                catch (Win32Exception ex)
                {
                    throw new IOException($"ffmpeg cannot be started: {ex.Message}", ex);
                }

                try
                {
                    process.BeginErrorReadLine();
                    watchdog.CancelAfter(FirstImageTimeout);

                    // A pending read of the output ends only when the process does.
                    using (watchdog.Token.Register(() => Kill(process)))
                    {
                        await MjpegFrameReader.ReadFramesAsync(process.StandardOutput.BaseStream, jpeg =>
                        {
                            // A stream that stops sending is reopened.
                            watchdog.CancelAfter(CameraStreamReader.StallTimeout);
                            imageArrived(jpeg);
                        }, watchdog.Token).ConfigureAwait(false);
                    }

                    watchdog.Token.ThrowIfCancellationRequested();
                    await process.WaitForExitAsync(watchdog.Token).ConfigureAwait(false);
                }
                finally
                {
                    Kill(process);
                }

                if (refusal != null && (refusal.StartsWith("401", StringComparison.Ordinal) || refusal.StartsWith("403", StringComparison.Ordinal)))
                {
                    throw new UnauthorizedAccessException("the camera refuses the username or the password");
                }

                throw new EndOfStreamException(refusal == null ? "the camera does not answer or closed the stream" : $"the camera answers {refusal}");
            }
        }

        private static void Kill(Process process)
        {
            try
            {
                process.Kill();
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is Win32Exception)
            {
                // It has ended already.
            }
        }
    }
}
