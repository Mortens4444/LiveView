using Database.Enums;
using Database.Models;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.Controls;
using Mtf.LanguageService;
using Mtf.LanguageService.Windows.Forms;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using System;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class LogViewer : BaseView, ILogViewerView
    {
        /// <summary>The items of the combo box of the log types.</summary>
        private static readonly (LogType Type, string Text)[] LogTypes =
        {
            (LogType.Any, "All"),
            (LogType.Operation, "Operations"),
            (LogType.Event, "Events"),
            (LogType.Error, "Errors"),
            (LogType.Message, "Messages")
        };

        private LogViewerPresenter presenter;

        public MtfListView LvOperationsEventsAndErrors => lvOperationsEventsAndErrors;

        public LogViewer(IServiceProvider serviceProvider) : base(serviceProvider, typeof(LogViewerPresenter))
        {
            InitializeComponent();

            permissionManager.ApplyPermissionsOnControls(this);

            Translator.Translate(this);

            cbLogType.Items.AddRange(LogTypes.Select(logType => (object)Lng.Elem(logType.Text)).ToArray());
            cbLogType.SelectedIndex = 0;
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

        [RequirePermission(LogManagementPermissions.Select)]
        private void CbLogType_SelectionChangeCommitted(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter?.GetLogs();
        }

        private void ChkDates_CheckedChanged(object sender, EventArgs e)
        {
            foreach (Control control in gbDates.Controls)
            {
                control.Enabled = control == chkDates || chkDates.Checked;
            }
        }

        private void ChkMaximumRows_CheckedChanged(object sender, EventArgs e)
        {
            nudMaxRows.Enabled = chkMaximumRows.Checked;
        }

        public void ShowResultCount(int count)
        {
            lblResults.Text = count.ToString();
        }

        public LogEntryFilter GetLogEntryFilter()
        {
            // The entries are stored in UTC, but the date and the time are chosen (and shown in the list) in local time.
            var from = dtpFrom.Value.Date.AddHours((int)nudFromHour.Value).AddMinutes((int)nudFromMinutes.Value).ToUniversalTime();
            var to = dtpTo.Value.Date.AddHours((int)nudToHour.Value).AddMinutes((int)nudToMinutes.Value).AddSeconds(59).ToUniversalTime();

            return new LogEntryFilter
            {
                From = chkDates.Checked ? from : new DateTime(1800, 1, 1),
                To = chkDates.Checked ? to : DateTime.MaxValue,
                LogType = (int)LogTypes[cbLogType.SelectedIndex].Type,
                MaxRows = chkMaximumRows.Checked ? (int)nudMaxRows.Value : Int32.MaxValue,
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
