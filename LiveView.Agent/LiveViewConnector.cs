using LiveView.Agent.Dto;
using LiveView.Agent.Services;
using LiveView.Core.Dto;
using LiveView.Core.Enums.Network;
using LiveView.Core.Extensions;
using LiveView.Core.Interfaces;
using LiveView.Core.Services;
using LiveView.Core.Services.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using Mtf.MessageBoxes;
using Mtf.Network;
using Mtf.Network.EventArg;
using Mtf.Network.Services;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Agent
{
    public class LiveViewConnector : IDisposable
    {
        private const string PressCtrlCToExit = "Press Ctrl+C to exit.";
        
        private readonly Dictionary<long, ProcessInfo> cameraProcesses = new Dictionary<long, ProcessInfo>();
        private readonly Dictionary<long, ProcessInfo> sequenceProcesses = new Dictionary<long, ProcessInfo>();
        private readonly Dictionary<string, VideoCapture> videoCaptures = new Dictionary<string, VideoCapture>();
        private readonly Dictionary<string, Server> cameraServers = new Dictionary<string, Server>(); // cameraServers and videoCaptures should be in the same dictionary
        private readonly Dictionary<string, CancellationTokenSource> cancellationTokenSources = new Dictionary<string, CancellationTokenSource>();

        private readonly ILogger<LiveViewConnector> logger;
        private readonly IDisplayManager displayManager;

        private Client client;
        private bool disposed;

        public LiveViewConnector(ILogger<LiveViewConnector> logger,
            IDisplayManager displayManager)
        {
            this.logger = logger;
            this.displayManager = displayManager;
        }

        ~LiveViewConnector()
        {
            Dispose(false);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (!disposed)
            {
                if (disposing)
                {
                    client?.Dispose();
                }

                disposed = true;
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <param name="protectedVncPassword">
        /// The VNC password encrypted with the camera stream password (SharedSecretProtector), so that LiveView does not have
        /// to ask for it; the connection itself is plain text. Empty: LiveView asks for it.
        /// </param>
        /// <param name="screenCameras">LiveView shows their addresses. Null: the screens are not shared as cameras.</param>
        /// <param name="videoCameras">LiveView shows their addresses too. Null: no video file is shared.</param>
        /// <param name="vncSoundPort">The port of <see cref="VncSound"/>, 0: no sound is shared.</param>
        public async Task ConnectAsync(string serverIp, ushort serverPort, ushort vncServerPort, string protectedVncPassword, ScreenCameras screenCameras, VideoCameras videoCameras, ushort vncSoundPort, CancellationToken cancellationToken = default)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    Console.WriteLine($"Attempt to connect {serverIp}:{serverPort}.");
                    client = new Client(serverIp, serverPort);
                    client.DataArrived += ClientDataArrivedEventHandler;
                    client.Connect();
                    var hostInfo = client.Socket?.LocalEndPoint?.GetEndPointInfo(NetUtils.GetLocalIPAddresses);
                    if (await client.SendAsync($"{NetworkCommand.RegisterAgent}|{hostInfo}|{Dns.GetHostName()}|{vncServerPort}|{protectedVncPassword}|{GetCameraAddresses(screenCameras, videoCameras, client.Socket)}|{vncSoundPort}", true).ConfigureAwait(false))
                    {
                        foreach (var display in GetDisplays())
                        {
                            display.Host = client.Socket.LocalEndPoint.ToString();
                            Console.WriteLine($"Registering display {display}.");
                            await client.SendAsync($"{NetworkCommand.RegisterDisplay}|{hostInfo}|{display.Serialize()}", true).ConfigureAwait(false);
                        }

                        // name=ip:port, as the MAUI agent sends it. Not the server's ToString(): for a server listening on every
                        // interface that lists all local addresses joined by '|', which cuts the message where LiveView splits it.
                        var agentAddress = ((IPEndPoint)client.Socket.LocalEndPoint).Address;
                        await client.SendAsync($"{NetworkCommand.VideoCaptureSourcesResponse}|{string.Join(";", cameraServers.Select(kvp => $"{kvp.Key}={agentAddress}:{kvp.Value.ListenerPortOfServer}"))}", true).ConfigureAwait(false);

                        Console.WriteLine($"Connected to server {serverIp}:{serverPort}.");
                        Console.WriteLine(PressCtrlCToExit);

                        while (!cancellationToken.IsCancellationRequested)
                        {
                            await Task.Delay(1000, cancellationToken).ConfigureAwait(false);
                            if (!await client.SendAsync($"{NetworkCommand.Ping}|{hostInfo}", true).ConfigureAwait(false))
                            {
                                break;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    logger?.LogError(ex, "Agent connection failed.");
                    Console.Error.WriteLine($"Connection failed: {ex}");
                }
                finally
                {
                    // Also when LiveView closed the connection: the next one is a new client.
                    client?.Disconnect();
                }

                await Task.Delay(5000, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>None when LiveView started this agent: it runs on the same computer, it would show every display twice.</summary>
        private List<DisplayDto> GetDisplays()
        {
            return LocalAgent.IsStartedByLiveView ? new List<DisplayDto>() : displayManager.GetAll();
        }

        /// <summary>The addresses of the screens and the video files that the computer of LiveView can reach, separated by semicolons.</summary>
        private static string GetCameraAddresses(ScreenCameras screenCameras, VideoCameras videoCameras, Socket socket)
        {
            var isLiveViewOnThisComputer = ((IPEndPoint)socket.LocalEndPoint).Address.Equals(((IPEndPoint)socket.RemoteEndPoint).Address);
            var addresses = new List<string>();
            if (screenCameras != null && (isLiveViewOnThisComputer || !screenCameras.IsLocalOnly))
            {
                addresses.AddRange(screenCameras.Addresses);
            }
            if (videoCameras != null && (isLiveViewOnThisComputer || !videoCameras.IsLocalOnly))
            {
                addresses.AddRange(videoCameras.Addresses);
            }
            return String.Join(";", addresses);
        }

        private void ClientDataArrivedEventHandler(object sender, DataArrivedEventArgs e)
        {
            try
            {
                var commands = AgentCommandFactory.Create(logger, cameraServers, cameraProcesses, sequenceProcesses, client, e.Data, videoCaptures, cancellationTokenSources);
                foreach (var command in commands)
                {
                    command.Execute();
                    Console.WriteLine($"{command.GetType().Name} executed in agent.");
                }
            }
            catch (Exception ex)
            {
                var message = $"Message parse or execution failed in agent: {ex}.";
                Console.Error.WriteLine(message);
                logger?.LogException(ex, message);
            }
        }

        public CancellationTokenSource CreateCancellationTokenSource(string videoCaptureIdentifier)
        {
            var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSources.Add(videoCaptureIdentifier, cancellationTokenSource);
            return cancellationTokenSource;
        }

        public void AddVideoCaptureWithServer(string videoCaptureId, VideoCapture videoCapture, Server server)
        {
            videoCaptures.Add(videoCaptureId, videoCapture);
            cameraServers.Add(videoCaptureId, server);
        }

        public void Disconnect()
        {
            if (client != null && client.Socket != null)
            {
                var hostInfo = client.Socket?.LocalEndPoint?.GetEndPointInfo(NetUtils.GetLocalIPAddresses);
                client.Send($"{NetworkCommand.UnregisterAgent}|{hostInfo}|{Dns.GetHostName()}", true);
                foreach (var display in GetDisplays())
                {
                    display.Host = client.Socket?.LocalEndPoint?.ToString();
                    client.Send($"{NetworkCommand.UnregisterDisplay}|{display.Serialize()}", true);
                }

                client.Dispose();
            }

            foreach (var videoCapture in videoCaptures)
            {
                try
                {
                    if (!videoCapture.Value.IsDisposed)
                    {
                        videoCapture.Value.Release();
                    }
                }
                catch (Exception ex)
                {
                    DebugErrorBox.Show(ex);
                }
            }

            foreach (var cameraServer in cameraServers)
            {
                try
                {
                    cameraServer.Value.Stop();
                    cameraServer.Value.Dispose();
                }
                catch (Exception ex)
                {
                    DebugErrorBox.Show(ex);
                }
            }

            // They are waited for: the agent stops right after this.
            Task.WaitAll(cameraProcesses.Values.Select(cameraProcess => Core.Services.ProcessUtils.CloseCameraAsync(cameraProcess.Process)).ToArray());

            foreach (var sequenceProcess in sequenceProcesses)
            {
                Core.Services.ProcessUtils.Kill(sequenceProcess.Value.Process);
            }
        }
    }
}
