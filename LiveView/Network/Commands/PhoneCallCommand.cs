using LiveView.Core.Interfaces;
using System.Net.Sockets;

namespace LiveView.Network.Commands
{
    /// <summary>A message of a phone about a video call.</summary>
    public class PhoneCallCommand : ICommand
    {
        private readonly string[] message;
        private readonly Socket phone;

        public PhoneCallCommand(string[] message, Socket phone)
        {
            this.message = message;
            this.phone = phone;
        }

        public void Execute()
        {
            Globals.PhoneCalls.Receive(phone, message);
        }
    }
}
