using LiveView.Core.Dto;
using LiveView.Core.Interfaces;
using LiveView.Core.Services;
using System.Linq;

namespace LiveView.Network.Commands
{
    public class UnregisterDisplayCommand : ICommand
    {
        private readonly string displayJson;

        public UnregisterDisplayCommand(string displayJson)
        {
            this.displayJson = displayJson;
        }

        public void Execute()
        {
            var display = DisplayDto.GetFromJsonText(displayJson);
            var registeredDisplay = DisplayManager.RemoteDisplays.FirstOrDefault(remoteDisplay => remoteDisplay.Id == display.Id);
            if (registeredDisplay != null)
            {
                DisplayManager.RemoteDisplays.Remove(registeredDisplay);
            }
        }
    }
}
