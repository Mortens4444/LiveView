using LiveView.Core.Interfaces;
using System.Net.Sockets;

namespace LiveView.Network.Commands
{
    /// <summary>The speech of a phone is over.</summary>
    public class VoiceStopCommand : ICommand
    {
        private readonly Socket phone;

        public VoiceStopCommand(Socket phone)
        {
            this.phone = phone;
        }

        public void Execute()
        {
            Globals.VoiceReceiver.Stop(phone);
        }
    }
}
