using Database.Models;
using Mtf.Controls;

namespace LiveView.Interfaces
{
    public interface ILogViewerView : IView
    {
        MtfListView LvOperationsEventsAndErrors { get; }

        LogEntryFilter GetLogEntryFilter();

        void ShowResultCount(int count);

        void ShowText(string title, string text);
    }
}
