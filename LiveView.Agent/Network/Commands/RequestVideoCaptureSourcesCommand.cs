using LiveView.Core.Enums.Network;
using LiveView.Core.Interfaces;
using Mtf.Network;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace LiveView.Agent.Network.Commands
{
    public class RequestVideoCaptureSourcesCommand : ICommand
    {
        private readonly Client client;
        private readonly Dictionary<string, Server> cameraServers;

        public RequestVideoCaptureSourcesCommand(Client client, Dictionary<string, Server> cameraServers)
        {
            this.client = client;
            this.cameraServers = cameraServers;
        }

        public void Execute()
        {
            // name=ip:port, like LiveViewConnector sends it at the registration. Not the server's ToString(): for a server
            // listening on every interface that lists all local addresses joined by '|', which cuts the message where
            // LiveView splits it.
            var agentAddress = ((IPEndPoint)client.Socket.LocalEndPoint).Address;
            client.Send($"{NetworkCommand.VideoCaptureSourcesResponse}|{String.Join(";", cameraServers.Select(kvp => $"{kvp.Key}={agentAddress}:{kvp.Value.ListenerPortOfServer}"))}", true);
        }
    }
}
