using Database.Enums;
using System.Windows.Forms;

namespace LiveView.Interfaces
{
    public interface IServerAndCameraManagementView : IView
    {
        TreeView ServersAndCameras { get; }

        Button BtnNewCamera { get; }

        Button BtnModify { get; }

        Button BtnRemove { get; }

        Button BtnProperties { get; }

        Button BtnMotionDetection { get; }

        Button BtnSynchronize { get; }

        Button BtnStart { get; }

        Button BtnStop { get; }

        Button BtnRestart { get; }

        SynchronizationMode GetSynchronizationMode();
    }
}
