using LiveView.Core.Interfaces;
using System.Net.Sockets;

namespace LiveView.Network.Commands
{
    public class UnregisterVideoSourceCommand : ICommand
    {
        private readonly Socket cameraSocket;

        public UnregisterVideoSourceCommand(Socket cameraSocket)
        {
            this.cameraSocket = cameraSocket;
        }

        public void Execute()
        {
            Globals.RemoveCamera(cameraSocket);
        }
    }
}
