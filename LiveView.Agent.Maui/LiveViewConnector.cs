using LiveView.Agent.Maui.Enums.Network;
using LiveView.Agent.Maui.Network.Commands;
using LiveView.Agent.Maui.Services;
using LiveView.Core.Services;
using Mtf.Extensions;
using Mtf.Network;
using Mtf.Network.EventArg;
using Mtf.Network.Services;
using System.Net;

namespace LiveView.Agent.Maui
{
    /// <summary>
    /// Keeps the agent registered at the LiveView server: connects, registers, announces the camera server and pings
    /// it every second. A lost or failed connection is closed and made again after a delay. Everything runs off the UI
    /// thread: Client.Connect() blocks until it connects or times out.
    /// </summary>
    public sealed class LiveViewConnector : IDisposable
    {
        private const int PingIntervalMilliseconds = 1000;
        private const int ReconnectDelayMilliseconds = 5000;

        private readonly Func<IEnumerable<CameraFeed>> getCameras;
        private readonly Func<string, Task> stopVideoCapture;

        /// <summary>
        /// Never disposed: the connection loop may still read its token after Dispose(), and without CancelAfter() it
        /// holds nothing that needs disposing.
        /// </summary>
        private readonly CancellationTokenSource cancellationTokenSource = new();

        /// <summary>
        /// The pictures of a call are long messages, they arrive in several parts. Every connection has its own one.
        /// </summary>
        private MessageLineBuffer lineBuffer = new();

        private Client? client;
        private volatile bool isConnected;
        private bool started;
        private bool disposed;

        /// <param name="getCameras">The cameras that LiveView can watch now; it is called on a background thread.</param>
        /// <param name="stopVideoCapture">Called with the identifier of a video capture that LiveView wants to stop.</param>
        public LiveViewConnector(Func<IEnumerable<CameraFeed>> getCameras, Func<string, Task> stopVideoCapture)
        {
            this.getCameras = getCameras;
            this.stopVideoCapture = stopVideoCapture;
        }

        /// <summary>
        /// LiveView has registered the phone.
        /// </summary>
        public bool IsConnected => isConnected;

        /// <summary>
        /// Raised on a background thread with a short description of the connection state.
        /// </summary>
        public event EventHandler<string>? StatusChanged;

        /// <summary>
        /// Raised on a background thread with the answer of LiveView to a speech: empty when it is played, otherwise the reason why not.
        /// </summary>
        public event EventHandler<string>? VoiceAnswered;

        /// <summary>
        /// Raised on the receiving thread with the parts of a message about a video call, see <see cref="LiveViewCall"/>.
        /// </summary>
        public event EventHandler<string[]>? CallMessageArrived;

        /// <summary>
        /// Raised on a background thread when the connection ended; the connector makes it again.
        /// </summary>
        public event EventHandler? Disconnected;

        public void Start(string serverHost, ushort serverPort)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (started)
            {
                throw new InvalidOperationException("The connector has already been started.");
            }

            started = true;
            var cancellationToken = cancellationTokenSource.Token;
            _ = Task.Run(() => RunAsync(serverHost, serverPort, cancellationToken));
        }

        /// <summary>
        /// Stops the connection loop. The connection itself is closed by the loop, off the calling thread.
        /// </summary>
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            StatusChanged = null;
            cancellationTokenSource.Cancel();
        }

        /// <returns>False when there is no connection to LiveView.</returns>
        public bool Send(string message)
        {
            return Volatile.Read(ref client)?.Send(message, true) ?? false;
        }

        public void OnVoiceAnswered(string error)
        {
            VoiceAnswered?.Invoke(this, error);
        }

        public void OnCallMessageArrived(string[] message)
        {
            CallMessageArrived?.Invoke(this, message);
        }

        public void SendVideoCaptureSourcesToLiveView()
        {
            var connection = Volatile.Read(ref client);
            if (connection != null)
            {
                SendVideoCaptureSources(connection);
            }
        }

        private async Task RunAsync(string serverHost, ushort serverPort, CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var connection = new Client(serverHost, serverPort);
                lineBuffer = new MessageLineBuffer();
                connection.DataArrived += ClientDataArrivedEventHandler;
                Volatile.Write(ref client, connection);
                string status;
                try
                {
                    OnStatusChanged($"Connecting to {serverHost}:{serverPort}...");
                    connection.Connect();
                    var hostInfo = connection.Socket?.LocalEndPoint?.GetEndPointInfo(NetUtils.GetLocalIPAddresses);

                    // The empty parts belong to the Windows agents: a VNC password, screen cameras and a sound port. The last one tells that LiveView may call the phone.
                    var capability = CallDevice.IsSupported ? "||||calls" : String.Empty;
                    if (connection.Send($"{NetworkCommand.RegisterAgent}|{hostInfo}|{Dns.GetHostName()}|0{capability}", true))
                    {
                        isConnected = true;
                        OnStatusChanged($"Connected to {serverHost}:{serverPort} from {GetLocalAddress(connection)}");
                        SendVideoCaptureSources(connection);

                        while (!cancellationToken.IsCancellationRequested)
                        {
                            await Task.Delay(PingIntervalMilliseconds, cancellationToken).ConfigureAwait(false);
                            if (!connection.IsConnected || !connection.Send($"{NetworkCommand.Ping}|{hostInfo}", true))
                            {
                                break;
                            }
                        }
                    }
                    status = "Connection lost";
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Connection to LiveView failed: {ex}");
                    status = $"Connection failed: {ex.Message}";
                }
                finally
                {
                    isConnected = false;
                    _ = Interlocked.CompareExchange(ref client, null, connection);
                    connection.DataArrived -= ClientDataArrivedEventHandler;
                    connection.Dispose();
                    Disconnected?.Invoke(this, EventArgs.Empty);
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                OnStatusChanged($"{status}, reconnecting in {ReconnectDelayMilliseconds / 1000} s");
                try
                {
                    await Task.Delay(ReconnectDelayMilliseconds, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async void ClientDataArrivedEventHandler(object? sender, DataArrivedEventArgs e)
        {
            try
            {
                if (sender is not Client connection)
                {
                    return;
                }

                var messages = connection.Encoding.GetString(lineBuffer.Append(e.Data));
                var commands = MauiAgentCommandFactory.Create(this, stopVideoCapture, messages);
                foreach (var command in commands)
                {
                    await command.ExecuteAsync().ConfigureAwait(false);
                    if (command is not MauiAgentCallCommand)
                    {
                        // During a call there are dozens of them in every second.
                        Console.WriteLine($"{command.GetType().Name} executed in MAUI agent.");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Message parse or execution failed in MAUI agent: {ex}.");
            }
        }

        /// <summary>
        /// LiveView connects to the capture server at the address the agent reached LiveView from, so the announced
        /// address is the local address of this connection.
        /// </summary>
        private void SendVideoCaptureSources(Client connection)
        {
            var address = GetLocalAddress(connection);
            var cameras = String.Join(';', getCameras().Select(camera => $"{camera.Name}={address}:{camera.Port}"));
            if (cameras.Length > 0)
            {
                connection.Send($"{NetworkCommand.VideoCaptureSourcesResponse}|{cameras}", true);
            }
        }

        private static IPAddress GetLocalAddress(Client connection)
        {
            return (connection.Socket?.LocalEndPoint as IPEndPoint)?.Address ?? IPAddress.Loopback;
        }

        private void OnStatusChanged(string status)
        {
            StatusChanged?.Invoke(this, status);
        }
    }
}
