using LiveView.Core.Interfaces;
using LiveView.Core.Services.Net;
using LiveView.Models.Dependencies;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using System;
using System.Linq;
using System.Net.Sockets;

namespace LiveView.Network.Commands
{
    public class RegisterAgentCommand : ICommand
    {
        private readonly string hostInfo;
        private readonly string hostName;
        private readonly ushort vncServerPort;
        private readonly string protectedVncPassword;
        private readonly Socket agentSocket;
        private readonly MainPresenterDependencies dependencies;

        /// <param name="protectedVncPassword">
        /// The VNC password of the agent, encrypted with the camera stream password (SharedSecretProtector); null or empty
        /// if the agent has no camera stream password (or is older).
        /// </param>
        public RegisterAgentCommand(string hostInfo, string hostName, string vncServerPort, string protectedVncPassword, Socket agentSocket, MainPresenterDependencies dependencies)
        {
            this.hostInfo = hostInfo;
            this.hostName = hostName;
            _ = UInt16.TryParse(vncServerPort, out this.vncServerPort);
            this.protectedVncPassword = protectedVncPassword;
            this.agentSocket = agentSocket;
            this.dependencies = dependencies;
        }

        public void Execute()
        {
            Globals.Agents[hostInfo] = agentSocket; // It may be there with its previous connection.
            var serverIp = hostInfo.GetIpAddressFromEndPoint();
            var agent = dependencies.AgentRepository.SelectWhere(new { ServerIp = serverIp }).FirstOrDefault();
            var newAgent = new Database.Models.Agent
            {
                Id = agent?.Id ?? 0,
                ServerIp = serverIp,
                VncServerPort = vncServerPort,
                AgentPort = hostInfo.GetPortFromEndPoint()
            };
            if (agent == null)
            {
                dependencies.AgentRepository.Insert(newAgent);
            }
            else
            {
                dependencies.AgentRepository.Update(newAgent);
            }

            StoreVncPassword(serverIp);
        }

        /// <summary>
        /// Keeps the VNC password of the agent in memory only, so that opening its VNC window does not ask for it.
        /// </summary>
        private void StoreVncPassword(string serverIp)
        {
            var key = Globals.GetVncPasswordKey(serverIp, vncServerPort);
            if (String.IsNullOrEmpty(protectedVncPassword))
            {
                _ = Globals.AgentVncPasswords.TryRemove(key, out _);
                return;
            }

            try
            {
                if (SharedSecretProtector.TryUnprotect(protectedVncPassword, CameraStreamPassword.Get(), SharedSecretProtector.VncPasswordPurpose, out var vncPassword))
                {
                    Globals.AgentVncPasswords[key] = vncPassword;
                    return;
                }

                _ = Globals.AgentVncPasswords.TryRemove(key, out _);
                dependencies.Logger.LogWarning($"The agent {hostName} ({hostInfo}) has a different camera stream password than LiveView: " +
                    "its cameras cannot be watched, and its VNC password has to be typed in. Set the password of the General options, Camera streams tab, in its configuration.");
            }
            catch (Exception ex)
            {
                dependencies.Logger.LogError(ex, $"The VNC password of the agent {hostName} ({hostInfo}) cannot be read.");
            }
        }
    }
}
