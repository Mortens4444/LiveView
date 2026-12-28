using LiveView.Core.Enums.Network;
using LiveView.Core.Interfaces;
using System.Net.Sockets;

namespace LiveView.Network.Commands
{
    /// <summary>A piece of the speech of a phone.</summary>
    public class VoiceDataCommand : ICommand
    {
        private readonly string number;
        private readonly string data;
        private readonly Socket phone;

        public VoiceDataCommand(string number, string data, Socket phone)
        {
            this.number = number;
            this.data = data;
            this.phone = phone;
        }

        public void Execute()
        {
            var error = Globals.VoiceReceiver.Play(phone, number, data);
            if (error != null)
            {
                Globals.Server.SendMessageToClient(phone, $"{NetworkCommand.VoiceAnswer}|{error}", true);
            }
        }
    }
}
