using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Controls;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Extensions;
using LiveView.Services;
using LiveView.Services.LicensePlates;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.MessageBoxes;
using Mtf.MessageBoxes.Enums;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using Mtf.Police.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Forms
{
    /// <summary>
    /// The license plates that were seen since the start of LiveView, and the stored (wanted) ones, with their pictures.
    /// The other pages hold the cars that were too fast between two cameras, the settings of these road sections, and every plate when they are stored.
    /// Only those of the cameras the logged in user may view. A double click opens the page of the plate on police.hu.
    /// </summary>
    public sealed class LicensePlatesForm : Form
    {
        private static readonly Icon WindowIcon = Icon.FromHandle(Properties.Resources.license_plate.GetHicon());

        private readonly LicensePlateMonitor monitor;
        private readonly IReadLicensePlateRepository repository;
        private readonly ICameraRepository cameraRepository;
        private readonly PermissionManager<User> permissionManager;
        private readonly ILogger<MainForm> logger;
        private readonly Dictionary<int, Camera> cameras;
        private readonly ListView plates;
        private readonly LicensePlatePicture picture = new LicensePlatePicture();
        private readonly SpeedingView speeding;
        private readonly Label status;
        private readonly Button updateButton;
        private readonly Button deleteButton;
        private readonly Timer statusTimer = new Timer { Interval = 1000 };

        public LicensePlatesForm(LicensePlateMonitor monitor, IReadLicensePlateRepository repository, IRoadSectionRepository roadSectionRepository,
            ISpeedViolationRepository speedViolationRepository, ICameraRepository cameraRepository, PermissionManager<User> permissionManager, ILogger<MainForm> logger)
        {
            this.monitor = monitor;
            this.repository = repository;
            this.cameraRepository = cameraRepository;
            this.permissionManager = permissionManager;
            this.logger = logger;
            cameras = cameraRepository.SelectAll().Where(camera => CameraPermissionChecker.MayView(permissionManager.CurrentUser, camera)).ToDictionary(camera => camera.Id);

            Text = Lng.Elem("License plate recognition");
            Icon = WindowIcon;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1000, 600);
            MinimumSize = new Size(640, 320);

            plates = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
            plates.Columns.Add(Lng.Elem("Date"), 130);
            plates.Columns.Add(Lng.Elem("Camera"), 130);
            plates.Columns.Add(Lng.Elem("License-plate"), 90);
            plates.Columns.Add(Lng.Elem("Confidence"), 80, HorizontalAlignment.Right);
            plates.Columns.Add(Lng.Elem("Status"), 140);
            plates.SelectedIndexChanged += (sender, e) => ShowSelected();
            plates.DoubleClick += (sender, e) => OpenPage();

            status = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(6) };
            var camerasButton = new Button { Text = $"{Lng.Elem("Cameras")}…", AutoSize = true };
            camerasButton.Click += (sender, e) => CreateCameraMenu().Show(camerasButton, new Point(0, camerasButton.Height));
            updateButton = new Button { Text = Lng.Elem("Update the list"), AutoSize = true };
            updateButton.Click += (sender, e) =>
            {
                _ = this.monitor.WantedPlates.UpdateAsync();
                ShowStatus();
            };
            deleteButton = new Button { Text = Lng.Elem("Delete"), AutoSize = true, Enabled = false };
            deleteButton.Click += (sender, e) => DeleteSelected();

            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3) };
            tools.Controls.AddRange(new Control[] { camerasButton, updateButton, deleteButton, status });
            var split = new SplitContainer { Dock = DockStyle.Fill, Size = ClientSize, SplitterDistance = 560, FixedPanel = FixedPanel.Panel1 };
            split.Panel1.Controls.Add(plates);
            split.Panel2.Controls.Add(picture);

            var pages = new TabControl { Dock = DockStyle.Fill };
            pages.TabPages.Add(Lng.Elem("License-plate"));
            pages.TabPages.Add(Lng.Elem("Average speed"));
            pages.TabPages.Add(Lng.Elem("Road sections"));
            pages.TabPages.Add(Lng.Elem("All plates"));
            pages.TabPages[0].Controls.Add(split);
            pages.TabPages[0].Controls.Add(tools);
            speeding = new SpeedingView(monitor, speedViolationRepository, repository, cameras, permissionManager, logger) { Dock = DockStyle.Fill };
            pages.TabPages[1].Controls.Add(speeding);
            pages.TabPages[2].Controls.Add(new RoadSectionsView(monitor, roadSectionRepository, cameras, permissionManager, logger) { Dock = DockStyle.Fill });
            pages.TabPages[3].Controls.Add(new SeenLicensePlatesView(monitor, cameras, permissionManager, logger) { Dock = DockStyle.Fill });
            Controls.Add(pages);

            var stored = repository.SelectAll().Select(plate => new LicensePlateSighting
            {
                Id = plate.Id,
                CameraId = plate.CameraId,
                Confidence = plate.Confidence,
                LicensePlate = plate.LicensePlate,
                Status = plate.Status,
                TimeUtc = DateTime.SpecifyKind(plate.ReadDate, DateTimeKind.Utc)
            });
            plates.Items.AddRange(stored.Concat(monitor.Sightings.Where(sighting => sighting.Id == null)).Where(IsVisible).OrderByDescending(sighting => sighting.TimeUtc).Select(ToItem).ToArray());

            monitor.Seen += Monitor_Seen;
            statusTimer.Tick += (sender, e) => ShowStatus();
            statusTimer.Start();
            ShowStatus();
        }

        /// <summary>Shows a plate that was seen just now.</summary>
        public void Select(LicensePlateSighting sighting)
        {
            var item = plates.Items.Cast<ListViewItem>().FirstOrDefault(candidate => candidate.Tag == sighting || (sighting.Id.HasValue && ((LicensePlateSighting)candidate.Tag).Id == sighting.Id));
            if (item != null)
            {
                item.Selected = true;
                item.EnsureVisible();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                monitor.Seen -= Monitor_Seen;
                statusTimer.Dispose();
            }

            base.Dispose(disposing);
        }

        /// <summary>Every camera, the ones whose plates are read are checked. A camera that the user may not view cannot be chosen, but it tells why.</summary>
        public ContextMenuStrip CreateCameraMenu()
        {
            var mayUpdate = permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed;
            var result = new ContextMenuStrip();
            foreach (var camera in cameraRepository.SelectAll().OrderBy(camera => camera.CameraName, StringComparer.CurrentCultureIgnoreCase))
            {
                var mayView = CameraPermissionChecker.MayView(permissionManager.CurrentUser, camera);
                var name = (camera.CameraName ?? String.Empty).Replace("&", "&&");
                var item = new ToolStripMenuItem(mayView ? name : $"{name} ({Lng.Elem("no permission to view it, see User and group management")})")
                {
                    Checked = camera.RecognizePlates,
                    Enabled = mayView && mayUpdate
                };
                item.Click += (sender, e) => ReadPlates(camera.Id, !item.Checked);
                result.Items.Add(item);
            }

            return result;
        }

        private void ReadPlates(int cameraId, bool read)
        {
            // It may have been changed since the menu was opened.
            var camera = cameraRepository.Select(cameraId);
            if (camera == null)
            {
                return;
            }

            camera.RecognizePlates = read;
            cameraRepository.Update(camera);
            cameras[camera.Id] = camera;
            logger.LogInfo(CameraManagementPermissions.Update, "Camera '{0}' properties has been changed.", camera.CameraName);
            monitor.RefreshCameras();
        }

        private LicensePlateSighting Selected => plates.SelectedItems.Count == 0 ? null : (LicensePlateSighting)plates.SelectedItems[0].Tag;

        private bool IsVisible(LicensePlateSighting sighting)
        {
            return cameras.ContainsKey(sighting.CameraId);
        }

        private void Monitor_Seen(object sender, LicensePlateSighting sighting)
        {
            if (IsVisible(sighting))
            {
                plates.Items.Insert(0, ToItem(sighting));
            }
        }

        private ListViewItem ToItem(LicensePlateSighting sighting)
        {
            var result = new ListViewItem(new[]
            {
                sighting.TimeUtc.ToLocalTime().ToString(),
                cameras[sighting.CameraId].CameraName,
                sighting.LicensePlate,
                $"{sighting.Confidence}%",
                Lng.Elem(GetStatusName(sighting.Status))
            })
            { Tag = sighting };
            SetColors(result, sighting.Status);
            return result;
        }

        internal static string GetStatusName(LicensePlateStatus status)
        {
            return status == LicensePlateStatus.Wanted ? "Wanted" : status == LicensePlateStatus.MayBeWanted ? "May be wanted" : "Not wanted";
        }

        internal static void SetColors(ListViewItem item, LicensePlateStatus status)
        {
            if (status != LicensePlateStatus.NotWanted)
            {
                item.BackColor = Color.MistyRose;
                item.ForeColor = Color.DarkRed;
            }
        }

        private void ShowSelected()
        {
            var sighting = Selected;
            deleteButton.Enabled = sighting?.Id != null && permissionManager.HasPermission(CameraManagementPermissions.Delete) == AccessResult.Allowed;

            picture.ShowPicture(sighting == null ? null : sighting.Picture ?? repository.Select(sighting.Id.Value)?.Image);
        }

        private void DeleteSelected()
        {
            var sighting = Selected;
            if (sighting?.Id == null || ConfirmBox.Show(Text, Lng.Elem("Are you sure you want to delete this license plate and its picture?"), Decide.No) != DialogResult.Yes)
            {
                return;
            }

            repository.Delete(sighting.Id.Value);
            logger.LogInfo(CameraManagementPermissions.Delete, "License plate '{0}' has been deleted.", sighting.LicensePlate);
            plates.SelectedItems[0].Remove();
            speeding.Reload();
        }

        private void OpenPage()
        {
            var sighting = Selected;
            // Only a plate of the wanted list is sent to the page.
            if (sighting != null && sighting.Status != LicensePlateStatus.NotWanted)
            {
                using (Process.Start(new ProcessStartInfo(new KoralOptions().BuildRequestUrl(monitor.WantedPlates.GetListedForm(sighting.LicensePlate))) { UseShellExecute = true }))
                {
                }
            }
        }

        private void ShowStatus()
        {
            var wanted = monitor.WantedPlates;
            var list = wanted.IsUpdating
                ? Lng.Elem("The list of the wanted plates is being updated…")
                : $"{Lng.Elem("Wanted plates")}: {wanted.Count}{(wanted.UpdatedAt.HasValue ? $" ({wanted.UpdatedAt.Value.ToLocalTime():g})" : String.Empty)}{(wanted.Error == null ? String.Empty : $", {wanted.Error}")}";
            var hint = monitor.CameraCount == 0 ? $" ({Lng.Elem("choose the ones whose license plates are read")})" : String.Empty;
            status.Text = $"{Lng.Elem("Cameras")}: {monitor.CameraCount}{hint}. {list}";
            updateButton.Enabled = !wanted.IsUpdating;
        }
    }
}
