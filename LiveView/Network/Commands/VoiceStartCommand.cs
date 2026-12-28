using LiveView.Core.Enums.Network;
using LiveView.Core.Interfaces;
using System.Net.Sockets;

namespace LiveView.Network.Commands
{
    /// <summary>A phone wants to speak through this computer.</summary>
    public class VoiceStartCommand : ICommand
    {
        private readonly string token;
        private readonly Socket phone;

        public VoiceStartCommand(string token, Socket phone)
        {
            this.token = token;
            this.phone = phone;
        }

        public void Execute()
        {
            Globals.Server.SendMessageToClient(phone, $"{NetworkCommand.VoiceAnswer}|{Globals.VoiceReceiver.Start(phone, token)}", true);
        }
    }
}
