using System.Drawing;
using System.Windows.Forms;

namespace LiveView.Interfaces
{
    public interface IControlCenterView : IBaseDisplayView
    {
        Label LblSequenceName { get; }

        Label LblNumberOfCameras { get; }

        Label LblGridName { get; }

        Label LblGridNumber { get; }

        Label LblSecondsLeft { get; }

        Point HomeLocation { get; }

        Panel PDisplayDevices { get; }

        void InitializeMouseUpdateTimer(Panel panel);

        ListView LvCameras { get; }

        ListView LvSequences { get; }

        ListView LvTemplates { get; }

        /// <summary>The heights of the parts that the user can change, see <see cref="Database.Enums.Setting.ControlCenterSectionHeights"/>.</summary>
        string SectionHeights { get; set; }

        /// <summary>An empty list takes no room.</summary>
        void ShowLists(bool hasSequences, bool hasTemplates);

        void ShowActiveSequence(bool isShown);
    }
}
