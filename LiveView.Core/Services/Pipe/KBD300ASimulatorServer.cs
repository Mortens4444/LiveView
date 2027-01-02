using Mtf.MessageBoxes;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Core.Services.Pipe
{
    /// <summary>
    /// Receives the messages of the KBD300A simulator in a camera window, on two pipes: the common one belongs to one window at a time (the first one, after its closing
    /// to another one), the other one is the own pipe of the camera, which the simulator uses after the camera was selected (its number and the Cam button).
    /// </summary>
    public class KBD300ASimulatorServer
    {
        private const int RetryIntervalInMs = 500;
        private const int StopTimeoutInMs = 1000;

        private readonly List<Task> serverTasks = new List<Task>();
        private readonly BackgroundMessageBox messageBox = new BackgroundMessageBox();
        private readonly Action<string> showUnknownMessage;
        private CancellationTokenSource cts = new CancellationTokenSource();

        /// <param name="showUnknownMessage">Shows a message that is not executed, and returns when the user has closed it; null: in a message box.</param>
        public KBD300ASimulatorServer(Action<string> showUnknownMessage = null)
        {
            this.showUnknownMessage = showUnknownMessage ?? (message => InfoBox.Show("Information", $"Unknown message arrived: {message}"));
        }

        /// <summary>The own pipe of a camera.</summary>
        public static string GetCameraPipeName(string pipeName, long cameraId)
        {
            return $"{pipeName}_{cameraId}";
        }

        /// <summary>Starts the common pipe and the own pipe of the camera.</summary>
        public void StartPipeServerAsync(string pipeName, long cameraId, Func<string, bool> execute)
        {
            StartPipeServerAsync(pipeName, execute);
            StartPipeServerAsync(GetCameraPipeName(pipeName, cameraId), execute);
        }

        /// <param name="execute">Executes a message of the simulator; returns false when it does not know it. A message that is not executed is shown.</param>
        public void StartPipeServerAsync(string pipeName, Func<string, bool> execute = null)
        {
            var token = cts.Token;
            serverTasks.Add(Task.Run(() => RunAsync(pipeName, execute, token)));
        }

        /// <summary>The wait is limited: the execution of a message may take long, which must not hold up the closing of the camera window.</summary>
        public void Stop()
        {
            cts.Cancel();
            _ = Task.WaitAll(serverTasks.ToArray(), StopTimeoutInMs);
            serverTasks.Clear();
            cts.Dispose();
            cts = new CancellationTokenSource();
        }

        private async Task RunAsync(string pipeName, Func<string, bool> execute, CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    using (var server = CreateServer(pipeName))
                    {
                        if (server == null)
                        {
                            await Task.Delay(RetryIntervalInMs, token).ConfigureAwait(false);
                            continue;
                        }

                        try
                        {
                            await server.WaitForConnectionAsync(token).ConfigureAwait(false);

                            using (var reader = new StreamReader(server))
                            {
                                string message;

                                while (!token.IsCancellationRequested && (message = await reader.ReadLineAsync(token).ConfigureAwait(false)) != null)
                                {
                                    if (execute == null || !execute(message))
                                    {
                                        // Not here: the next message may be the one that stops the camera, and nobody would receive it.
                                        var unknownMessage = message;
                                        messageBox.Show(() => showUnknownMessage(unknownMessage));
                                    }
                                }
                            }
                        }
                        catch (IOException)
                        {
                            // Client disconnected, continue listening
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Stopped
            }
        }

        /// <summary>Returns null while another camera window has the pipe.</summary>
        private static NamedPipeServerStream CreateServer(string pipeName)
        {
            try
            {
                return new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
