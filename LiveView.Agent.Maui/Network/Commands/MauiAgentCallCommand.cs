using LiveView.Agent.Maui.Interfaces;

namespace LiveView.Agent.Maui.Network.Commands
{
    /// <summary>
    /// A message of LiveView about a video call.
    /// </summary>
    public class MauiAgentCallCommand : IAsyncCommand
    {
        private readonly LiveViewConnector liveViewConnector;
        private readonly string[] message;

        public MauiAgentCallCommand(LiveViewConnector liveViewConnector, string[] message)
        {
            this.liveViewConnector = liveViewConnector;
            this.message = message;
        }

        public Task ExecuteAsync()
        {
            liveViewConnector.OnCallMessageArrived(message);
            return Task.CompletedTask;
        }
    }
}
