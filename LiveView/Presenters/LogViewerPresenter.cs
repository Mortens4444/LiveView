using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.MessageBoxes.Enums;
using Mtf.Permissions.Enums;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class LogViewerPresenter : BasePresenter
    {
        private ILogViewerView view;
        private readonly ReadOnlyCollection<Operation> operations;
        private readonly ILogRepository logRepository;
        private readonly ReadOnlyCollection<User> users;
        private readonly ILogger<LogViewer> logger;

        public LogViewerPresenter(LogViewerPresenterDependencies dependencies)
            : base(dependencies)
        {
            operations = dependencies.OperationRepository.SelectAll();
            logRepository = dependencies.LogRepository;
            logger = dependencies.Logger;
            // The deleted users too: their log entries are kept.
            users = dependencies.UserRepository.SelectAllWithInactive();
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as ILogViewerView;
        }

        public void DeleteAllLogs()
        {
            if (!ShowConfirm("Are you sure you want to delete all log entries?", Decide.No))
            {
                return;
            }

            logRepository.DeleteAll();
            logger.LogInfo(LogManagementPermissions.Delete, "All log entries have been deleted.");
        }

        public void GetLogs()
        {
            var filter = view.GetLogEntryFilter();
            var entries = logRepository.SelectWhere(filter);
            view.LvOperationsEventsAndErrors.AddItems(entries, ToListViewItem);
        }

        public override void Load()
        {
            GetLogs();
        }

        private ListViewItem ToListViewItem(LogEntry entry)
        {
            // The entries without an operation or event are not only errors, e.g. "CameraApp.exe started" is one of them too.
            var isMessage = entry.LogType == LogType.Error && entry.OtherInformation?.Contains("exception", StringComparison.OrdinalIgnoreCase) != true;
            var result = new ListViewItem(Lng.Elem(isMessage ? "Message" : entry.LogType.ToString()));
            result.SubItems.Add(entry.Date.ToLocalTime().ToString());
            result.SubItems.Add(users.FirstOrDefault(user => user.Id == entry.UserId)?.Username ?? String.Empty);
            if (entry.OperationId.HasValue)
            {
                var operation = operations.First(o => o.Id == entry.OperationId);
                result.SubItems.Add($"{Lng.Elem(operation.PermissionGroup.Replace("ManagementPermissions", String.Empty))} {Lng.Elem(operation.PermissionValue)}");
                result.SubItems.Add(Lng.Elem(entry.OtherInformation));
            }
            else if (entry.UserEventId.HasValue)
            {
                //var @event = events.First(o => o.Id == entry.OperationId);
                result.SubItems.Add(Lng.Elem("Event"));
                result.SubItems.Add(Lng.Elem(entry.OtherInformation));
            }
            else
            {
                result.SubItems.Add(Lng.Elem(isMessage ? "Message" : "Exception"));
                result.SubItems.Add(entry.OtherInformation);
            }
            
            return result;
        }

        /// <summary>The list shows only the beginning of a long entry (e.g. a stack trace) in one line: the whole text is shown in its own window.</summary>
        public void ShowSelectedEntry()
        {
            var item = view.LvOperationsEventsAndErrors.FocusedItem;
            if (item == null)
            {
                return;
            }

            // The last column is the text of the entry, the ones before it (kind, date, user, operation) identify it.
            var texts = item.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(subItem => subItem.Text).ToList();
            var title = String.Join(" - ", texts.Take(texts.Count - 1).Where(text => !String.IsNullOrEmpty(text)));
            view.ShowText(title, texts.Last());
        }

        public void CopyToClipboard()
        {
            try
            {
                view.LvOperationsEventsAndErrors.CopyToClipboard();
            }
            catch (Exception ex)
            {
                logger.LogException(ex);
                ShowError(ex);
            }
        }
    }
}
