using Database.Enums;
using Database.Models;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.Controls;
using Mtf.LanguageService.Windows.Forms;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using System;

namespace LiveView.Forms
{
    public partial class LogViewer : BaseView, ILogViewerView
    {
        private LogViewerPresenter presenter;

        public MtfListView LvOperationsEventsAndErrors => lvOperationsEventsAndErrors;

        public LogViewer(IServiceProvider serviceProvider) : base(serviceProvider, typeof(LogViewerPresenter))
        {
            InitializeComponent();

            permissionManager.ApplyPermissionsOnControls(this);

            Translator.Translate(this);
        }

        [RequirePermission(LogManagementPermissions.Select)]
        private void LogViewer_Shown(object sender, EventArgs e)
        {
            presenter = Presenter as LogViewerPresenter;
            permissionManager.EnsurePermissions();
            presenter.Load();
        }

        [RequirePermission(LogManagementPermissions.Select)]
        private void BtnGetLogs_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.GetLogs();
        }

        [RequirePermission(LogManagementPermissions.Delete)]
        private void BtnDeleteAllLogs_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.DeleteAllLogs();
        }

        public LogEntryFilter GetLogEntryFilter()
        {
            var fromDate = dtpFrom.Value.ToUniversalTime();
            var toDate = dtpTo.Value.ToUniversalTime();

            return new LogEntryFilter
            {
                From = chkDates.Checked ? new DateTime(fromDate.Year, fromDate.Month, fromDate.Day, (int)nudFromHour.Value, (int)nudFromMinutes.Value, 0) : new DateTime(1800, 1, 1),
                To = chkDates.Checked ? new DateTime(toDate.Year, toDate.Month, toDate.Day, (int)nudToHour.Value, (int)nudToMinutes.Value, 59) : DateTime.MaxValue,
                LogType = (int)(rbAll.Checked ? LogType.Any : rbOperations.Checked ? LogType.Operation : rbEvents.Checked ? LogType.Event : LogType.Error),
                MaxRows = (int)nudMaxRows.Value,
                OtherInformationPart = tbOtherInformationPart.Text,
                UserId = 0,
                Offset = 0
            };
        }

        [RequirePermission(LogManagementPermissions.Select)]
        private void TsmiCopyToClipboard_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.CopyToClipboard();
        }

        [RequirePermission(LogManagementPermissions.Select)]
        private void LvOperationsEventsAndErrors_ItemActivate(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowSelectedEntry();
        }

        public void ShowText(string title, string text)
        {
            using (var form = new TextViewerForm(title, text))
            {
                form.ShowDialog(this);
            }
        }
    }
}
