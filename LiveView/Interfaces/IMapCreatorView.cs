using Mtf.Controls;
using System.Windows.Forms;

namespace LiveView.Interfaces
{
    public interface IMapCreatorView : IView
    {
        MovableSizablePanel PTemplate { get; }

        Panel PCanvas { get; }

        ComboBox CbMap { get; }

        RichTextBox RtbComment { get; }

        ContextMenuStrip CmsObjectMenu { get; }

        OpenFileDialog OpenFileDialog { get; }

        ToolStripMenuItem TsmiOpenCamera { get; }

        ToolStripMenuItem TsmiOpenMap { get; }

        ToolStripMenuItem TsmiGoToPreset { get; }

        ImageList IlImages { get; }
    }
}
