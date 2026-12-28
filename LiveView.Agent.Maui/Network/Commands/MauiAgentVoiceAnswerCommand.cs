using LiveView.Agent.Maui.Interfaces;

namespace LiveView.Agent.Maui.Network.Commands
{
    /// <summary>
    /// The answer of LiveView to a speech: an empty error means that it is played.
    /// </summary>
    public class MauiAgentVoiceAnswerCommand : IAsyncCommand
    {
        private readonly LiveViewConnector liveViewConnector;
        private readonly string error;

        public MauiAgentVoiceAnswerCommand(LiveViewConnector liveViewConnector, string error)
        {
            this.liveViewConnector = liveViewConnector;
            this.error = error;
        }

        public Task ExecuteAsync()
        {
            liveViewConnector.OnVoiceAnswered(error);
            return Task.CompletedTask;
        }
    }
}
