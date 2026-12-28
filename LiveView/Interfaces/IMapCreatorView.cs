using Mtf.Controls;
using System.Windows.Forms;

namespace LiveView.Interfaces
{
    public interface IMapCreatorView : IView
    {
        MovableSizablePanel PTemplate { get; }

        Panel PCanvas { get; }

        /// <summary>The 3D model of the map, in the place of <see cref="PCanvas"/>.</summary>
        IMap3DView Map3DView { get; }

        /// <summary>Holds the objects of the 3D model. It is never seen: <see cref="Map3DView"/> shows them.</summary>
        Panel PModelObjects { get; }

        /// <summary>What the map shows, in the order of <see cref="Database.Enums.MapViewMode"/>.</summary>
        ComboBox CbViewMode { get; }

        ComboBox CbMap { get; }

        RichTextBox RtbComment { get; }

        ContextMenuStrip CmsObjectMenu { get; }

        OpenFileDialog OpenFileDialog { get; }

        ToolStripMenuItem TsmiOpenCamera { get; }

        ToolStripMenuItem TsmiOpenMap { get; }

        ToolStripMenuItem TsmiGoToPreset { get; }

        ToolStripMenuItem TsmiShowPicture { get; }

        ImageList IlImages { get; }
    }
}
