using LiveView.Core.Interfaces;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Models.Dependencies;
using System;
using System.Net.Sockets;

namespace LiveView.Network.Commands
{
    public class RegisterSequenceCommand : ICommand
    {
        private readonly string hostInfo;
        private readonly Socket sequenceSocket;
        private readonly Database.Models.Agent agent;
        private readonly int userId;
        private readonly int sequenceId;
        private readonly int displayId;
        private readonly int processId;
        private readonly bool isMdi;

        public RegisterSequenceCommand(string hostInfo, string userId, string sequenceId, string displayId, string isMdi, string processId, string agentId, Socket sequenceSocket, MainPresenterDependencies dependencies)
        {
            this.hostInfo = hostInfo;
            this.sequenceSocket = sequenceSocket;

            var myAgentId = Parser.ToInt32(agentId);
            if (myAgentId != 0)
            {
                agent = dependencies.AgentRepository.Select(myAgentId);
            }
            this.userId = Parser.ToInt32(userId);
            this.sequenceId = Parser.ToInt32(sequenceId);
            this.displayId = Parser.ToInt32(displayId);
            bool.TryParse(isMdi, out this.isMdi);
            this.processId = Parser.ToInt32(processId);
        }

        public void Execute()
        {
            KeepAlive(sequenceSocket);

            // The address may still belong to a sequence that stopped without unregistering itself: the new one replaces it.
            Globals.SequenceProcesses[hostInfo] = new SequenceProcessInfo
            {
                Agent = agent,
                SequenceSocket = sequenceSocket,
                UserId = userId,
                SequenceId = sequenceId,
                DisplayId = displayId,
                IsMdi = isMdi,
                ProcessId = processId
            };
        }

        /// <summary>
        /// The connection of a computer that was turned off or lost its network stays open, because nothing tells the server about it. With this the
        /// operating system checks it when no message arrives, and closes it (see the checks of MainPresenter).
        /// </summary>
        private static void KeepAlive(Socket socket)
        {
            try
            {
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
                socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 10);
                socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 2);
            }
            catch (Exception ex) when (ex is SocketException || ex is ObjectDisposedException)
            {
                // The sequence has disconnected meanwhile.
            }
        }
    }
}
