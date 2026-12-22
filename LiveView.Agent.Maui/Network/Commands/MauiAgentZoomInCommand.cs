using LiveView.Agent.Maui.Interfaces;

namespace LiveView.Agent.Maui.Network.Commands
{
    public class MauiAgentZoomInCommand : IAsyncCommand
    {
        public Task ExecuteAsync()
        {
            // Logged only: commands arrive on the receiving thread, and a remote operator must not open dialogs on the phone.
            Console.WriteLine("Zoom in is not supported by the MAUI agent.");
            return Task.CompletedTask;
        }
    }
}
