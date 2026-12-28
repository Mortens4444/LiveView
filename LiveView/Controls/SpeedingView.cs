using Database.Interfaces;
using Database.Models;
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
    /// <summary>The cars that were too fast on a road section, with the pictures of the two cameras.</summary>
    public sealed class SpeedingView : UserControl
    {
        private readonly LicensePlateMonitor monitor;
        private readonly ISpeedViolationRepository repository;
        private readonly IReadLicensePlateRepository plateRepository;
        private readonly IReadOnlyDictionary<int, Camera> cameras;
        private readonly ListView violations;
        private readonly LicensePlatePicture firstPicture = new LicensePlatePicture();
        private readonly LicensePlatePicture secondPicture = new LicensePlatePicture();
        private readonly Button deleteButton;

        public SpeedingView(LicensePlateMonitor monitor, ISpeedViolationRepository repository, IReadLicensePlateRepository plateRepository, IReadOnlyDictionary<int, Camera> cameras,
            PermissionManager<User> permissionManager, ILogger<MainForm> logger)
        {
            this.monitor = monitor;
            this.repository = repository;
            this.plateRepository = plateRepository;
            this.cameras = cameras;
            Size = new Size(960, 480);

            violations = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
            foreach (var (name, width, alignment) in new[]
            {
                ("Date", 130, HorizontalAlignment.Left), ("License-plate", 90, HorizontalAlignment.Left), ("First camera", 140, HorizontalAlignment.Left), ("Second camera", 140, HorizontalAlignment.Left),
                ("Distance (m)", 90, HorizontalAlignment.Right), ("Time (s)", 70, HorizontalAlignment.Right), ("Speed limit (km/h)", 115, HorizontalAlignment.Right), ("Average speed (km/h)", 130, HorizontalAlignment.Right)
            })
            {
                violations.Columns.Add(Lng.Elem(name), width, alignment);
            }

            violations.SelectedIndexChanged += (sender, e) =>
            {
                var violation = Selected;
                deleteButton.Enabled = violation != null && permissionManager.HasPermission(CameraManagementPermissions.Delete) == AccessResult.Allowed;
                ShowPicture(firstPicture, violation?.FirstReadLicensePlateId, violation?.FirstCameraId, violation?.FirstReadDate);
                ShowPicture(secondPicture, violation?.SecondReadLicensePlateId, violation?.SecondCameraId, violation?.SecondReadDate);
            };

            deleteButton = new Button { Text = Lng.Elem("Delete"), AutoSize = true, Enabled = false };
            deleteButton.Click += (sender, e) =>
            {
                var violation = Selected;
                if (violation != null && ConfirmBox.Show(FindForm().Text, Lng.Elem("Are you sure you want to delete this item and its pictures?"), Decide.No) == DialogResult.Yes)
                {
                    repository.Delete(violation.Id);
                    logger.LogInfo(CameraManagementPermissions.Delete, "Speed violation of license plate '{0}' has been deleted.", violation.LicensePlate);
                    violations.SelectedItems[0].Remove();
                }
            };

            var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3) };
            tools.Controls.Add(deleteButton);
            var pictures = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            pictures.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            pictures.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            pictures.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            pictures.Controls.Add(firstPicture, 0, 0);
            pictures.Controls.Add(secondPicture, 1, 0);
            var split = new SplitContainer { Dock = DockStyle.Fill, Size = Size, Orientation = Orientation.Horizontal, SplitterDistance = 170, FixedPanel = FixedPanel.Panel1 };
            split.Panel1.Controls.Add(violations);
            split.Panel2.Controls.Add(pictures);
            Controls.Add(split);
            Controls.Add(tools);

            Reload();
            monitor.Speeding += Monitor_Speeding;
        }

        /// <summary>The deletion of a license plate deletes these too.</summary>
        public void Reload()
        {
            violations.Items.Clear();
            violations.Items.AddRange(repository.SelectAll().Where(IsVisible).OrderByDescending(violation => violation.SecondReadDate).Select(ToItem).ToArray());
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                monitor.Speeding -= Monitor_Speeding;
            }

            base.Dispose(disposing);
        }

        private SpeedViolation Selected => violations.SelectedItems.Count == 0 ? null : (SpeedViolation)violations.SelectedItems[0].Tag;

        private bool IsVisible(SpeedViolation violation)
        {
            return cameras.ContainsKey(violation.FirstCameraId) && cameras.ContainsKey(violation.SecondCameraId);
        }

        private void Monitor_Speeding(object sender, SpeedViolation violation)
        {
            if (IsVisible(violation))
            {
                violations.Items.Insert(0, ToItem(violation));
            }
        }

        private ListViewItem ToItem(SpeedViolation violation)
        {
            return new ListViewItem(new[]
            {
                ToLocalTime(violation.SecondReadDate).ToString(),
                violation.LicensePlate,
                cameras[violation.FirstCameraId].CameraName,
                cameras[violation.SecondCameraId].CameraName,
                violation.DistanceInMeters.ToString(),
                (violation.SecondReadDate - violation.FirstReadDate).TotalSeconds.ToString("0.0"),
                violation.SpeedLimit.ToString(),
                violation.AverageSpeed.ToString("0")
            })
            { Tag = violation };
        }

        private void ShowPicture(LicensePlatePicture picture, int? plateId, int? cameraId, DateTime? time)
        {
            picture.ShowPicture(plateId == null ? null : plateRepository.Select(plateId.Value)?.Image,
                plateId == null ? String.Empty : $"{cameras[cameraId.Value].CameraName}, {ToLocalTime(time.Value):yyyy-MM-dd HH:mm:ss.f}");
        }

        /// <summary>The database does not tell that its times are UTC.</summary>
        private static DateTime ToLocalTime(DateTime time)
        {
            return DateTime.SpecifyKind(time, DateTimeKind.Utc).ToLocalTime();
        }
    }
}
