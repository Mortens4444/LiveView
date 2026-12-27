using Microsoft.Extensions.Logging;
using Mtf.Network.Interfaces;
using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.Net
{
    /// <summary>
    /// Gives the pictures of an image source to the webcam component (LiveView.Webcam\FrameReader.h): the length of a JPEG image (4 bytes, little endian),
    /// then the image; length 0 means that there is no picture now. The component runs in the Camera Frame Server service of Windows (Local Service), which
    /// opens the pipe only while an application uses the webcam: the source is captured only then.
    /// </summary>
    internal sealed class WebcamPipe : IDisposable
    {
        private const string NamePrefix = "LiveView.Webcam.";
        private const int BufferSize = 1024 * 1024;

        /// <summary>The wait after a failure (ms).</summary>
        private const int FailureDelay = 1000;

        private readonly IImageSource imageSource;
        private readonly TimeSpan interval;
        private readonly ILogger logger;
        private readonly CancellationTokenSource cancellationTokenSource = new CancellationTokenSource();

        /// <summary>The name cannot be guessed, so no other program can wait for the service with a pipe of the same name.</summary>
        private readonly string name = NamePrefix + Guid.NewGuid().ToString("N");

        public WebcamPipe(IImageSource imageSource, int fps, ILogger logger)
        {
            this.imageSource = imageSource ?? throw new ArgumentNullException(nameof(imageSource));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            interval = TimeSpan.FromSeconds(1.0 / Math.Max(1, fps));
        }

        public string FullName => $@"\\.\pipe\{name}";

        public void Start()
        {
            // The first instance is created here, so the pipe exists when the webcam appears.
            var pipe = Create();
            _ = Task.Run(() => AcceptAsync(pipe, cancellationTokenSource.Token));
        }

        public void Dispose()
        {
            // Not disposed: the connections that are just ending still use it.
            cancellationTokenSource.Cancel();
        }

        private NamedPipeServerStream Create()
        {
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
            security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null), PipeAccessRights.Read | PipeAccessRights.Synchronize, AccessControlType.Allow));
            return NamedPipeServerStreamAcl.Create(name, PipeDirection.Out, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous, 0, BufferSize, security);
        }

        private async Task AcceptAsync(NamedPipeServerStream pipe, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    pipe ??= Create();
                    await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                    var connected = pipe;
                    pipe = null;
                    _ = Task.Run(() => ServeAsync(connected, token), CancellationToken.None);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    logger.LogError(ex, $"Webcam pipe: {ex.Message}");
                    pipe?.Dispose();
                    pipe = null;
                    await Task.Delay(FailureDelay, CancellationToken.None).ConfigureAwait(false);
                }
            }
            pipe?.Dispose();
        }

        private async Task ServeAsync(NamedPipeServerStream pipe, CancellationToken token)
        {
            using (pipe)
            {
                string lastError = null;
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        var started = Environment.TickCount64;
                        var wait = interval;
                        var image = Array.Empty<byte>();
                        try
                        {
                            image = await imageSource.CaptureAsync(token).ConfigureAwait(false) ?? image;
                            lastError = null;
                        }
                        catch (Exception ex) when (!token.IsCancellationRequested)
                        {
                            // E.g. the computer is locked: the webcam is black meanwhile, it never shows an old picture.
                            wait = TimeSpan.FromMilliseconds(FailureDelay);
                            if (lastError != ex.Message)
                            {
                                lastError = ex.Message;
                                logger.LogError($"Webcam: {ex.GetBaseException().Message}");
                            }
                        }

                        var message = new byte[sizeof(int) + image.Length];
                        BinaryPrimitives.WriteInt32LittleEndian(message, image.Length);
                        image.CopyTo(message, sizeof(int));
                        await pipe.WriteAsync(message, token).ConfigureAwait(false);

                        wait -= TimeSpan.FromMilliseconds(Environment.TickCount64 - started);
                        if (wait > TimeSpan.Zero)
                        {
                            await Task.Delay(wait, token).ConfigureAwait(false);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is OperationCanceledException || ex is ObjectDisposedException)
                {
                    // The application closed the webcam, or the agent stops.
                }
            }
        }
    }
}
