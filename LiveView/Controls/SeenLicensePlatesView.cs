using Database.Enums;
using Database.Models;
using LiveView.Dto;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Services.LicensePlates;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.MessageBoxes;
using Mtf.MessageBoxes.Enums;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Controls
{
    /// <summary>Every license plate that was read, with a search, and the settings of storing them. See <see cref="SeenLicensePlateLog"/>.</summary>
    public sealed class SeenLicensePlatesView : UserControl
    {
        private const int MaxRows = 1000;

        private readonly LicensePlateMonitor monitor;
        private readonly SeenLicensePlateLog log;
        private readonly IReadOnlyDictionary<int, Camera> cameras;
        private readonly ILogger<MainForm> logger;
        private readonly CheckBox storeBox;
        private readonly NumericUpDown daysBox;
        private readonly TextBox searchBox = new TextBox { Width = 120, CharacterCasing = CharacterCasing.Upper };
        private readonly Label status = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(6) };
        private readonly ListView plates;
        private string searchedPart = String.Empty;

        public SeenLicensePlatesView(LicensePlateMonitor monitor, IReadOnlyDictionary<int, Camera> cameras, PermissionManager<User> permissionManager, ILogger<MainForm> logger)
        {
            this.monitor = monitor;
            this.cameras = cameras;
            this.logger = logger;
            log = monitor.SeenPlates;

            storeBox = new CheckBox { Text = Lng.Elem("Store every license plate that is read"), AutoSize = true, Checked = log.IsEnabled, Anchor = AnchorStyles.Left };
            daysBox = new NumericUpDown { Minimum = 1, Maximum = SeenLicensePlateLog.MaxRetentionDays, Value = log.RetentionDays, Width = 60 };
            var saveButton = new Button { Text = Lng.Elem("Save"), AutoSize = true };
            saveButton.Click += async (sender, e) => await SaveSettingsAsync();
            var settings = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3) };
            settings.Controls.AddRange(new Control[] { storeBox, CreateLabel("Delete them after (days):"), daysBox, saveButton });
            settings.Enabled = permissionManager.HasPermission(SettingsManagementPermissions.UpdateStatic) == AccessResult.Allowed;

            var searchButton = new Button { Text = Lng.Elem("Search"), AutoSize = true };
            searchButton.Click += (sender, e) => Search();
            searchBox.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    Search();
                }
            };
            var deleteButton = new Button { Text = Lng.Elem("Delete all"), AutoSize = true, Enabled = permissionManager.HasPermission(CameraManagementPermissions.Delete) == AccessResult.Allowed };
            deleteButton.Click += (sender, e) => DeleteAll();
            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3) };
            tools.Controls.AddRange(new Control[] { CreateLabel("License-plate"), searchBox, searchButton, deleteButton, status });

            plates = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
            plates.Columns.Add(Lng.Elem("Date"), 150);
            plates.Columns.Add(Lng.Elem("Camera"), 220);
            plates.Columns.Add(Lng.Elem("License-plate"), 110);
            plates.Columns.Add(Lng.Elem("Confidence"), 90, HorizontalAlignment.Right);
            plates.Columns.Add(Lng.Elem("Status"), 140);

            var help = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                Padding = new Padding(6),
                Text = Lng.Elem("License plates are personal data: store all of them only with a legal basis, for as short a time as possible, and tell people about it. They are stored without a picture.")
            };

            Controls.Add(plates);
            Controls.Add(tools);
            Controls.Add(settings);
            Controls.Add(help);
            Search();
            monitor.Seen += Monitor_Seen;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                monitor.Seen -= Monitor_Seen;
            }

            base.Dispose(disposing);
        }

        private static Label CreateLabel(string text)
        {
            return new Label { Text = Lng.Elem(text), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(6) };
        }

        private async System.Threading.Tasks.Task SaveSettingsAsync()
        {
            try
            {
                await log.SaveSettingsAsync(storeBox.Checked, (int)daysBox.Value);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                ErrorBox.Show(FindForm()?.Text, ex.Message);
                return;
            }

            logger.LogInfo(SettingsManagementPermissions.UpdateStatic, "Storing every license plate is {0}, they are deleted after {1} days.", storeBox.Checked ? "on" : "off", (int)daysBox.Value);
            if (!IsDisposed)
            {
                Search();
            }
        }

        /// <summary>"abc-123" finds ABC123: the plates are stored without a dash and spaces.</summary>
        private void Search()
        {
            searchedPart = new string(searchBox.Text.Where(Char.IsLetterOrDigit).ToArray());
            plates.Items.Clear();
            try
            {
                var found = log.Find(searchedPart, cameras.Keys, MaxRows);
                plates.Items.AddRange(found.Select(plate => ToItem(DateTime.SpecifyKind(plate.SeenDate, DateTimeKind.Utc), plate.CameraId, plate.LicensePlate, plate.Confidence, plate.Status)).ToArray());
                ShowCount();
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                // E.g. the table does not exist in an older database: the other pages have to work.
                status.Text = ex.Message;
            }
        }

        private void DeleteAll()
        {
            if (ConfirmBox.Show(FindForm()?.Text, Lng.Elem("Are you sure you want to delete every stored license plate, also the ones that are not in the list?"), Decide.No) != DialogResult.Yes)
            {
                return;
            }

            try
            {
                log.DeleteAll();
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                ErrorBox.Show(FindForm()?.Text, ex.Message);
                return;
            }

            logger.LogInfo(CameraManagementPermissions.Delete, "All seen license plates have been deleted.");
            Search();
        }

        private void Monitor_Seen(object sender, LicensePlateSighting sighting)
        {
            if (sighting.IsLogged && cameras.ContainsKey(sighting.CameraId) && sighting.LicensePlate.Contains(searchedPart, StringComparison.OrdinalIgnoreCase))
            {
                plates.Items.Insert(0, ToItem(sighting.TimeUtc, sighting.CameraId, sighting.LicensePlate, sighting.Confidence, sighting.Status));
                if (plates.Items.Count > MaxRows)
                {
                    plates.Items.RemoveAt(plates.Items.Count - 1);
                }

                ShowCount();
            }
        }

        private void ShowCount()
        {
            status.Text = plates.Items.Count < MaxRows
                ? $"{Lng.Elem("Found")}: {plates.Items.Count}"
                : $"{Lng.Elem("The newest ones are shown")}: {MaxRows}";
        }

        private ListViewItem ToItem(DateTime timeUtc, int cameraId, string licensePlate, int confidence, LicensePlateStatus plateStatus)
        {
            var result = new ListViewItem(new[] { timeUtc.ToLocalTime().ToString(), cameras[cameraId].CameraName, licensePlate, $"{confidence}%", Lng.Elem(LicensePlatesForm.GetStatusName(plateStatus)) });
            LicensePlatesForm.SetColors(result, plateStatus);
            return result;
        }
    }
}
