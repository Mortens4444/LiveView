using LiveView.Core.Interfaces;
using System.Net.Sockets;

namespace LiveView.Network.Commands
{
    public class UnregisterCameraCommand : ICommand
    {
        private readonly Socket cameraSocket;

        public UnregisterCameraCommand(Socket cameraSocket)
        {
            this.cameraSocket = cameraSocket;
        }

        public void Execute()
        {
            Globals.RemoveCamera(cameraSocket);
        }
    }
}
