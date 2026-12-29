using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Controls;
using LiveView.Core.Services;
using LiveView.Core.Services.Depth;
using LiveView.Dto;
using LiveView.Services;
using Mtf.LanguageService;
using Mtf.Permissions.Services;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace LiveView.Forms
{
    /// <summary>
    /// Shows the picture of a camera as a surface that can be turned. How far the things are, is estimated from the picture, or measured with a second camera beside the first one
    /// (LiveView.Depth.exe does it, see <see cref="DepthProcess"/>).
    /// </summary>
    public sealed class Picture3DForm : Form
    {
        private static readonly Icon WindowIcon = Icon.FromHandle(Properties.Resources.map_creator.GetHicon());

        private readonly MapObjectPictures cameraPictures;
        private readonly IGeneralOptionsRepository generalOptionsRepository;
        private readonly DepthProcess depthProcess;
        private readonly DepthCameraSettings settings;
        private readonly ComboBox cameraList = CreateCameraList();
        private readonly ComboBox secondCameraList = CreateCameraList();
        private readonly NumericUpDown angle = CreateNumber(20, 150);
        private readonly NumericUpDown secondAngle = CreateNumber(20, 150);
        private readonly NumericUpDown distance = CreateNumber(1, 1000);
        private readonly Button refreshButton = new Button { Text = Lng.Elem("Refresh"), AutoSize = true, Enabled = false };
        private readonly CheckBox liveCheckBox = new CheckBox { Text = Lng.Elem("Live picture"), AutoSize = true, Margin = new Padding(6, 7, 3, 3) };
        private readonly Control[] secondCameraControls;
        private readonly Depth3DView view = new Depth3DView { Dock = DockStyle.Fill };
        private readonly Label status = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = 40, Padding = new Padding(6, 3, 6, 3), TextAlign = ContentAlignment.MiddleLeft };
        private readonly Timer timer = new Timer { Interval = 200 };
        private CameraPictureSource source;
        private CameraPictureSource secondSource;
        private byte[] shownPicture;
        private bool isRequested;
        private bool isAlignmentRequested;
        private bool isCalculating;
        private bool isShowingSettings;

        public Picture3DForm(MapObjectPictures cameraPictures, ICameraRepository cameraRepository, PermissionManager<User> permissionManager, IGeneralOptionsRepository generalOptionsRepository, DepthProcess depthProcess)
        {
            this.cameraPictures = cameraPictures;
            this.generalOptionsRepository = generalOptionsRepository;
            this.depthProcess = depthProcess;
            settings = DepthCameraSettings.Parse(generalOptionsRepository.Get(Setting.DepthCameras, String.Empty));

            Text = Lng.Elem("3D picture");
            Icon = WindowIcon;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1100, 760);
            MinimumSize = new Size(700, 450);

            var cameras = cameraRepository.SelectAll().Where(camera => CameraPermissionChecker.MayView(permissionManager.CurrentUser, camera)).OrderBy(camera => camera.CameraName).ToArray();
            cameraList.Items.AddRange(cameras);
            secondCameraList.Items.Add(new Camera { CameraName = Lng.Elem("None: the depth is estimated") });
            secondCameraList.Items.AddRange(cameras);

            var alignButton = new Button { Text = Lng.Elem("Find the position of the cameras again"), AutoSize = true };
            alignButton.Click += (sender, e) => Request(true);
            refreshButton.Click += (sender, e) => Request(false);
            liveCheckBox.CheckedChanged += (sender, e) => Request(false);
            secondCameraControls = new Control[] { CreateLabel("Angle of view (°)"), secondAngle, CreateLabel("Distance of the two cameras (cm)"), distance, alignButton };

            var cameraTools = CreateTools(CreateLabel("Camera"), cameraList, CreateLabel("Angle of view (°)"), angle, refreshButton, liveCheckBox);
            var secondCameraTools = CreateTools(new Control[] { CreateLabel("Camera beside it"), secondCameraList }.Concat(secondCameraControls).ToArray());
            Controls.Add(view);
            Controls.Add(secondCameraTools);
            Controls.Add(cameraTools);
            Controls.Add(status);

            cameraList.SelectedItem = cameras.FirstOrDefault(camera => camera.Id == settings.CameraId);
            secondCameraList.SelectedItem = cameras.FirstOrDefault(camera => camera.Id == settings.SecondCameraId) ?? secondCameraList.Items[0];
            cameraList.SelectedIndexChanged += (sender, e) => SelectCameras();
            secondCameraList.SelectedIndexChanged += (sender, e) => SelectCameras();
            foreach (var number in new[] { angle, secondAngle, distance })
            {
                number.ValueChanged += (sender, e) => StoreSettings();
            }

            timer.Tick += Timer_Tick;
        }

        private Camera SelectedCamera => cameraList.SelectedItem as Camera;

        /// <summary>Null when the depth is only estimated from one picture.</summary>
        private Camera SelectedSecondCamera => secondCameraList.SelectedIndex > 0 ? (Camera)secondCameraList.SelectedItem : null;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            SelectCameras();
            timer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                source?.Dispose();
                secondSource?.Dispose();
                depthProcess.Dispose();
            }

            base.Dispose(disposing);
        }

        private static ComboBox CreateCameraList()
        {
            return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, DisplayMember = nameof(Camera.CameraName), Margin = new Padding(3, 4, 3, 3) };
        }

        private static NumericUpDown CreateNumber(int minimum, int maximum)
        {
            return new NumericUpDown { Minimum = minimum, Maximum = maximum, DecimalPlaces = 1, Width = 62, Margin = new Padding(3, 5, 3, 3) };
        }

        private static Label CreateLabel(string text)
        {
            return new Label { Text = Lng.Elem(text), AutoSize = true, Margin = new Padding(6, 8, 0, 3) };
        }

        private static FlowLayoutPanel CreateTools(params Control[] controls)
        {
            var result = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(3, 2, 3, 0) };
            result.Controls.AddRange(controls);
            return result;
        }

        private void SelectCameras()
        {
            source?.Dispose();
            secondSource?.Dispose();
            var (camera, secondCamera) = (SelectedCamera, SelectedSecondCamera);
            source = camera == null ? null : cameraPictures.Open(MapActionType.OpenCamera, camera.Id);
            secondSource = secondCamera == null ? null : cameraPictures.Open(MapActionType.OpenCamera, secondCamera.Id);

            isShowingSettings = true;
            angle.Value = ToNumber(angle, camera == null ? DepthCameraSettings.DefaultAngle : settings.GetAngle(camera.Id));
            secondAngle.Value = ToNumber(secondAngle, secondCamera == null ? DepthCameraSettings.DefaultAngle : settings.GetAngle(secondCamera.Id));
            distance.Value = ToNumber(distance, camera == null || secondCamera == null ? DepthCameraSettings.DefaultDistance : settings.GetDistance(camera.Id, secondCamera.Id));
            isShowingSettings = false;

            foreach (var control in secondCameraControls)
            {
                control.Visible = secondCamera != null;
            }

            StoreSettings();
            Request(true);
        }

        private static decimal ToNumber(NumericUpDown number, double value)
        {
            return Math.Clamp((decimal)value, number.Minimum, number.Maximum);
        }

        private void StoreSettings()
        {
            if (isShowingSettings)
            {
                return;
            }

            var (camera, secondCamera) = (SelectedCamera, SelectedSecondCamera);
            settings.CameraId = camera?.Id ?? 0;
            settings.SecondCameraId = secondCamera?.Id ?? 0;
            if (camera != null)
            {
                settings.SetAngle(camera.Id, (double)angle.Value);
                if (secondCamera != null)
                {
                    settings.SetAngle(secondCamera.Id, (double)secondAngle.Value);
                    settings.SetDistance(camera.Id, secondCamera.Id, (double)distance.Value);
                }
            }

            generalOptionsRepository.Set(Setting.DepthCameras, settings.ToString());
            Request(false);
        }

        /// <summary>The next picture is calculated.</summary>
        private void Request(bool align)
        {
            isRequested = true;
            isAlignmentRequested |= align;
            shownPicture = null;
            refreshButton.Enabled = SelectedCamera != null;
        }

        private async void Timer_Tick(object sender, EventArgs e)
        {
            if (isCalculating || (!isRequested && !liveCheckBox.Checked) || !TryGetPictures(out var picture, out var secondPicture))
            {
                return;
            }

            var request = new DepthRequest
            {
                Picture = picture,
                SecondPicture = secondPicture,
                Angle = (double)angle.Value,
                SecondAngle = (double)secondAngle.Value,
                Distance = (double)distance.Value / 100,
                Align = isAlignmentRequested
            };
            var (requestSource, secondRequestSource) = (source, secondSource);
            shownPicture = picture;
            isRequested = false;
            isAlignmentRequested = false;
            isCalculating = true;
            if (request.Align || !liveCheckBox.Checked)
            {
                status.Text = Lng.Elem("The depth is being calculated…");
            }

            try
            {
                var result = await depthProcess.CalculateAsync(request);
                if (!IsDisposed && requestSource == source && secondRequestSource == secondSource)
                {
                    ShowResult(result);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is ObjectDisposedException)
            {
                if (!IsDisposed)
                {
                    liveCheckBox.Checked = false;
                    isRequested = false;
                    status.Text = Lng.Elem(ex.Message);
                }
            }
            finally
            {
                isCalculating = false;
            }
        }

        /// <returns>False when there is no new picture; the status tells why there is none.</returns>
        private bool TryGetPictures(out byte[] picture, out byte[] secondPicture)
        {
            picture = source?.Latest;
            secondPicture = secondSource?.Latest;
            var secondCamera = SelectedSecondCamera;
            if (SelectedCamera == null)
            {
                status.Text = Lng.Elem("Choose a camera.");
                return false;
            }

            if (secondCamera != null && secondCamera.Id == SelectedCamera.Id)
            {
                status.Text = Lng.Elem("The two cameras have to be different.");
                return false;
            }

            if (picture == null || source.Message != null)
            {
                status.Text = GetMessage(SelectedCamera, source);
                return false;
            }

            if (secondCamera != null && (secondPicture == null || secondSource.Message != null))
            {
                status.Text = GetMessage(secondCamera, secondSource);
                return false;
            }

            return !ReferenceEquals(picture, shownPicture);
        }

        private static string GetMessage(Camera camera, CameraPictureSource source)
        {
            return $"{camera.CameraName}: {Lng.Elem(source == null ? "The picture of this camera cannot be shown here." : source.Message ?? String.Empty)}";
        }

        private void ShowResult(DepthResult result)
        {
            if (result.Error != null)
            {
                status.Text = Lng.Elem(result.Error);
                return;
            }

            view.ShowDepth(result);
            status.Text = Lng.Elem(result.IsMeasured
                ? "Click on a point to see how far it is from the camera, then on another one to see how far they are from each other. The sign ≈ means that only one camera saw the point, its distance is estimated."
                : "The depth is estimated from one picture: it tells what is nearer, not how many metres. To measure the distances, choose a camera beside it that sees the same things.");
        }
    }
}
