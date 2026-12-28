using Database.Interfaces;
using Database.Models;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Services.LicensePlates;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.MessageBoxes;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Controls
{
    /// <summary>The distance of two cameras and the speed limit between them.</summary>
    public sealed class RoadSectionsView : UserControl
    {
        private readonly LicensePlateMonitor monitor;
        private readonly IRoadSectionRepository repository;
        private readonly IReadOnlyDictionary<int, Camera> cameras;
        private readonly ILogger<MainForm> logger;
        private readonly ListView sections;
        private readonly ComboBox firstCamera;
        private readonly ComboBox secondCamera;
        private readonly NumericUpDown distance;
        private readonly NumericUpDown speedLimit;
        private readonly Button modifyButton;
        private readonly Button deleteButton;

        public RoadSectionsView(LicensePlateMonitor monitor, IRoadSectionRepository repository, IReadOnlyDictionary<int, Camera> cameras, PermissionManager<User> permissionManager, ILogger<MainForm> logger)
        {
            this.monitor = monitor;
            this.repository = repository;
            this.cameras = cameras;
            this.logger = logger;

            sections = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false };
            sections.Columns.Add(Lng.Elem("First camera"), 220);
            sections.Columns.Add(Lng.Elem("Second camera"), 220);
            sections.Columns.Add(Lng.Elem("Distance (m)"), 110, HorizontalAlignment.Right);
            sections.Columns.Add(Lng.Elem("Speed limit (km/h)"), 130, HorizontalAlignment.Right);
            sections.SelectedIndexChanged += (sender, e) => ShowSelected();

            firstCamera = CreateCameraBox();
            secondCamera = CreateCameraBox();
            distance = new NumericUpDown { Minimum = 10, Maximum = 100000, Value = 1000, Increment = 10, Width = 80 };
            speedLimit = new NumericUpDown { Minimum = 5, Maximum = 200, Value = 50, Increment = 5, Width = 60 };
            var addButton = new Button { Text = Lng.Elem("Add"), AutoSize = true };
            addButton.Click += (sender, e) => Save(new RoadSection());
            modifyButton = new Button { Text = Lng.Elem("Modify"), AutoSize = true };
            modifyButton.Click += (sender, e) => Save(Selected);
            deleteButton = new Button { Text = Lng.Elem("Delete"), AutoSize = true };
            deleteButton.Click += (sender, e) =>
            {
                repository.Delete(Selected.Id);
                logger.LogInfo(CameraManagementPermissions.Update, "Road section '{0}' has been deleted.", GetName(Selected));
                Reload();
            };

            var fields = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3) };
            fields.Controls.AddRange(new Control[]
            {
                CreateField("First camera", firstCamera), CreateField("Second camera", secondCamera), CreateField("Distance (m)", distance), CreateField("Speed limit (km/h)", speedLimit)
            });
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3) };
            buttons.Controls.AddRange(new Control[] { addButton, modifyButton, deleteButton });
            var help = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                Padding = new Padding(6),
                Text = Lng.Elem("The average speed is calculated in both directions from the arrival of the pictures (about 1 s accuracy). It is for information: this is not a certified speed meter.")
            };
            fields.Enabled = buttons.Enabled = permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed;

            Controls.Add(sections);
            Controls.Add(buttons);
            Controls.Add(fields);
            Controls.Add(help);
            Reload();
        }

        private RoadSection Selected => sections.SelectedItems.Count == 0 ? null : (RoadSection)sections.SelectedItems[0].Tag;

        private ComboBox CreateCameraBox()
        {
            var result = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220, DisplayMember = nameof(Camera.CameraName) };
            result.Items.AddRange(cameras.Values.OrderBy(camera => camera.CameraName).ToArray<object>());
            return result;
        }

        private static Control CreateField(string name, Control control)
        {
            var result = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, 6, 0) };
            result.Controls.Add(new Label { Text = Lng.Elem(name), AutoSize = true });
            result.Controls.Add(control);
            return result;
        }

        private void Reload()
        {
            sections.Items.Clear();
            sections.Items.AddRange(repository.SelectAll()
                .Where(section => cameras.ContainsKey(section.FirstCameraId) && cameras.ContainsKey(section.SecondCameraId))
                .Select(section => new ListViewItem(new[]
                {
                    cameras[section.FirstCameraId].CameraName, cameras[section.SecondCameraId].CameraName, section.DistanceInMeters.ToString(), section.SpeedLimit.ToString()
                })
                { Tag = section }).ToArray());
            ShowSelected();
            monitor.RefreshCameras();
        }

        private void ShowSelected()
        {
            var section = Selected;
            modifyButton.Enabled = deleteButton.Enabled = section != null;
            if (section != null)
            {
                firstCamera.SelectedItem = cameras[section.FirstCameraId];
                secondCamera.SelectedItem = cameras[section.SecondCameraId];
                distance.Value = Math.Clamp(section.DistanceInMeters, distance.Minimum, distance.Maximum);
                speedLimit.Value = Math.Clamp(section.SpeedLimit, speedLimit.Minimum, speedLimit.Maximum);
            }
        }

        private void Save(RoadSection section)
        {
            if (!(firstCamera.SelectedItem is Camera first) || !(secondCamera.SelectedItem is Camera second) || first.Id == second.Id)
            {
                ErrorBox.Show(FindForm().Text, Lng.Elem("Select two different cameras."));
                return;
            }

            section.FirstCameraId = first.Id;
            section.SecondCameraId = second.Id;
            section.DistanceInMeters = (int)distance.Value;
            section.SpeedLimit = (int)speedLimit.Value;
            if (section.Id == 0)
            {
                repository.Insert(section);
            }
            else
            {
                repository.Update(section);
            }

            logger.LogInfo(CameraManagementPermissions.Update, "Road section '{0}' has been saved: {1} m, {2} km/h.", GetName(section), section.DistanceInMeters, section.SpeedLimit);
            Reload();
        }

        private string GetName(RoadSection section)
        {
            return $"{cameras[section.FirstCameraId].CameraName} - {cameras[section.SecondCameraId].CameraName}";
        }
    }
}
