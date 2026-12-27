using LiveView.Core.Interfaces;
using LiveView.Core.Services;
using System.Net.Sockets;

namespace LiveView.Network.Commands
{
    public class SecondsLeftFromGridCommand : ICommand
    {
        private readonly int gridId;
        private readonly string secondsLeftToShow;
        private readonly Socket sequenceSocket;

        public SecondsLeftFromGridCommand(string gridId, string secondsLeftToShow, Socket sequenceSocket)
        {
            this.sequenceSocket = sequenceSocket;
            this.gridId = Parser.ToInt32(gridId);
            this.secondsLeftToShow = secondsLeftToShow;
        }

        public void Execute()
        {
            Globals.ControlCenter?.ShowGridInfo(sequenceSocket, gridId, secondsLeftToShow);
        }
    }
}
