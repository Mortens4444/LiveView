using LiveView.Agent.Maui.Interfaces;

namespace LiveView.Agent.Maui.Network.Commands
{
    /// <summary>
    /// Stops one video capture, like the Windows agent does: the connection to LiveView stays.
    /// </summary>
    public class MauiAgentStopVideoCaptureCommand : IAsyncCommand
    {
        private readonly Func<string, Task> stopVideoCapture;
        private readonly string videoCaptureId;

        public MauiAgentStopVideoCaptureCommand(Func<string, Task> stopVideoCapture, string videoCaptureId)
        {
            this.stopVideoCapture = stopVideoCapture;
            this.videoCaptureId = videoCaptureId;
        }

        public Task ExecuteAsync()
        {
            return stopVideoCapture(videoCaptureId);
        }
    }
}
