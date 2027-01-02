using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace LiveView.Core.Services.Pipe
{
    /// <summary>
    /// Sends the messages of a real Pelco KBD300A keyboard to the camera windows, on the pipes the simulator uses (see <see cref="KBD300ASimulatorServer"/>):
    /// on the common pipe until a camera is selected (2#a), then on the pipe of that camera. A camera that is moving when another one is selected is stopped:
    /// the message of the released joystick goes to the new one.
    /// </summary>
    public sealed class Kbd300AForwarder : IDisposable
    {
        private const int ConnectTimeoutInMs = 1000;
        private const int StopTimeoutInMs = 1000;
        private const string CameraSelection = "#a";
        private const string StopEverything = "sa";
        private static readonly Regex Move = new Regex("^(?<stop>~?)[0-9]*(?<command>[LRUDTW])a$", RegexOptions.CultureInvariant);

        private readonly string commonPipeName;
        private readonly Channel<string> messages = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
        private readonly CancellationTokenSource cts = new CancellationTokenSource();
        private readonly Task sending;
        private int disposed;

        public Kbd300AForwarder(string commonPipeName)
        {
            this.commonPipeName = commonPipeName ?? throw new ArgumentNullException(nameof(commonPipeName));
            var token = cts.Token;
            sending = Task.Run(() => SendMessagesAsync(token));
        }

        /// <summary>Sends a message in the background, after the earlier ones.</summary>
        public void Send(string message)
        {
            message = message?.Trim();
            if (!String.IsNullOrEmpty(message))
            {
                _ = messages.Writer.TryWrite(message);
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }

            _ = messages.Writer.TryComplete();
            cts.Cancel();
            if (sending.Wait(StopTimeoutInMs))
            {
                cts.Dispose();
            }
        }

        private async Task SendMessagesAsync(CancellationToken token)
        {
            var pipeName = commonPipeName;
            var moves = new HashSet<string>(); // started, but not stopped yet
            try
            {
                while (await messages.Reader.WaitToReadAsync(token).ConfigureAwait(false))
                {
                    while (messages.Reader.TryRead(out var message))
                    {
                        var nextPipeName = GetPipeName(message, pipeName);
                        if (nextPipeName != pipeName && moves.Count > 0)
                        {
                            _ = await TrySendAsync(pipeName, StopEverything, token).ConfigureAwait(false);
                            moves.Clear();
                        }

                        pipeName = nextPipeName;
                        FollowMoves(moves, message);
                        if (await TrySendAsync(pipeName, message, token).ConfigureAwait(false))
                        {
                            continue;
                        }

                        moves.Clear();
                        // Nobody receives the messages: the ones that arrived meanwhile are dropped too, a camera window opened later must not get old moves.
                        while (messages.Reader.TryRead(out var dropped))
                        {
                            pipeName = GetPipeName(dropped, pipeName);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Disposed
            }
        }

        private static void FollowMoves(HashSet<string> moves, string message)
        {
            if (message == StopEverything)
            {
                moves.Clear();
                return;
            }

            var match = Move.Match(message);
            if (!match.Success)
            {
                return;
            }

            var command = match.Groups["command"].Value;
            _ = match.Groups["stop"].Length == 0 ? moves.Add(command) : moves.Remove(command);
        }

        private string GetPipeName(string message, string currentPipeName)
        {
            return message.EndsWith(CameraSelection, StringComparison.Ordinal)
                && Int64.TryParse(message.Substring(0, message.Length - CameraSelection.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var cameraId)
                ? KBD300ASimulatorServer.GetCameraPipeName(commonPipeName, cameraId)
                : currentPipeName;
        }

        private static async Task<bool> TrySendAsync(string pipeName, string message, CancellationToken token)
        {
            try
            {
                using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous))
                {
                    await client.ConnectAsync(ConnectTimeoutInMs, token).ConfigureAwait(false);
                    await client.WriteAsync(Encoding.ASCII.GetBytes($"{message}\r\n"), token).ConfigureAwait(false);
                    await client.FlushAsync(token).ConfigureAwait(false);
                }
                return true;
            }
            catch (Exception ex) when (ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
