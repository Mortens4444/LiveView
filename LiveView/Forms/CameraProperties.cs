using Database.Models;
using Database.Services;
using LiveView.Core.Services.MotionRecording;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.Controls;
using Mtf.LanguageService;
using Mtf.LanguageService.Windows.Forms;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class CameraProperties : BaseView, ICameraPropertiesView
    {
        private CameraPropertiesPresenter presenter;

        public Camera Camera { get; }

        public TextBox TbCameraName => tbCameraName;

        public TextBox TbCameraGuid => tbCameraGuid;

        public TextBox TbCameraIpAddress => tbCameraIpAddress;

        public TextBox TbCameraUsername => tbCameraUsername;

        public PasswordBox TbCameraPassword => tbCameraPassword;

        public TextBox TbStreamUrl => tbStreamUrl;

        public NumericUpDown NudStreamId => nudStreamId;

        public NumericUpDown NudPresetNumber => nudPresetNumber;

        public NumericUpDown NudPatternNumber => nudPatternNumber;

        public ComboBox CbCameraFunctionType => cbCameraFunctionType;

        public ComboBox CbFullscreenMode => cbFullscreenMode;

        public ComboBox CbPresetName => cbPresetName;

        public ComboBox CbPatternName => cbPatternName;

        public TextBox TbCameraFunctionCallback => tbCameraFunctionCallback;

        public TextBox TbCameraFunctionCallbackParameters => tbCameraFunctionCallbackParameters;

        public MtfListView LvCameraFunctions => lvCameraFunctions;

        public OpenFileDialog OpenFileDialog => openFileDialog;

        public SaveFileDialog SaveFileDialog => saveFileDialog;

        public ComboBox CbManufacturer => cbManufacturer;

        public Button BtnFillCommands => btnFillCommands;

        public ComboBox CbVideoSources => cbVideoSource;

        public Label LblVideoSources => lblVideoSource;

        public PictureBox PbStreamUrl => pbStreamUrl;

        public CameraProperties(IServiceProvider serviceProvider, Camera camera) : base(serviceProvider, typeof(CameraPropertiesPresenter))
        {
            InitializeComponent();
            tbCameraPassword.ShowRealPasswordLength = AppConfig.GetBoolean(Database.Constants.ProtectPasswordLength);
            Camera = camera;

            permissionManager.ApplyPermissionsOnControls(this);

            Translator.Translate(this);

            // The URLs are shown with these placeholders, the credentials are only put in when LiveView connects to the camera.
            tbStreamUrl.PlaceholderText = $"rtsp://{CameraUrl.UsernamePlaceholder}:{CameraUrl.PasswordPlaceholder}@{CameraUrl.IpAddressPlaceholder}/stream";
            tbCameraFunctionCallback.PlaceholderText = $"http://{CameraUrl.IpAddressPlaceholder}/ptz.cgi?command=left&user={CameraUrl.UsernamePlaceholder}&pwd={CameraUrl.PasswordPlaceholder}";
            var ttHint = new ToolTip(components);
            var placeholderHint = $"{CameraUrl.UsernamePlaceholder}, {CameraUrl.PasswordPlaceholder}, {CameraUrl.IpAddressPlaceholder}: {Lng.Elem("LiveView replaces them with the username, the password and the IP address of the camera when it uses the URL.")}";
            ttHint.SetToolTip(tbStreamUrl, placeholderHint);
            ttHint.SetToolTip(tbCameraFunctionCallback, placeholderHint);
            ttHint.SetToolTip(btnFillCommands, Lng.Elem("Asks the camera which commands it knows, and adds the missing ones to the custom commands."));

            lblRecorderStatus = new Label
            {
                Name = "lblRecorderStatus",
                AutoSize = false,
                Location = new System.Drawing.Point(6, lblMotionRecordingFolderInfo.Bottom + 12),
                Size = new System.Drawing.Size(tpMotionRecording.ClientSize.Width - 12, 60),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            tpMotionRecording.Controls.Add(lblRecorderStatus);

            chkMotionPopup = new CheckBox
            {
                Name = "chkMotionPopup",
                Text = Lng.Elem("Open a popup window when the recorder service records a motion on this camera"),
                AutoSize = true,
                Location = new System.Drawing.Point(9, lblRecorderStatus.Bottom + 12)
            };
            tpMotionRecording.Controls.Add(chkMotionPopup);

            chkRecognizePlates = new CheckBox
            {
                Name = "chkRecognizePlates",
                Text = Lng.Elem("Read the license plates while LiveView runs, and look for them among the wanted ones"),
                AutoSize = true,
                Location = new System.Drawing.Point(9, chkMotionPopup.Bottom + 6)
            };
            ttHint.SetToolTip(chkRecognizePlates, Lng.Elem("Only the wanted plates are stored, with their picture. Tools > License plate recognition shows them."));
            tpMotionRecording.Controls.Add(chkRecognizePlates);

            // Preset number, name: the camera goes to the preset with its "PTZ load preset N position" custom command.
            btnGoToPreset = new Button
            {
                Name = "btnGoToPreset",
                Text = Lng.Elem("Go to preset"),
                Size = new System.Drawing.Size(110, cbPresetName.Height + 2),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                UseVisualStyleBackColor = true,
                Enabled = permissionManager.HasPermission(CameraManagementPermissions.Preset) == AccessResult.Allowed
            };
            cbPresetName.Width -= btnGoToPreset.Width + 6;
            btnGoToPreset.Location = new System.Drawing.Point(cbPresetName.Right + 6, cbPresetName.Top - 1);
            btnGoToPreset.Click += BtnGoToPreset_Click;
            tpGeneral.Controls.Add(btnGoToPreset);

            var tsmiRunCameraFunction = new ToolStripMenuItem(Lng.Elem("Run"))
            {
                Name = "tsmiRunCameraFunction",
                Enabled = permissionManager.HasPermission(CameraManagementPermissions.PTZ) == AccessResult.Allowed
            };
            tsmiRunCameraFunction.Click += TsmiRunCameraFunction_Click;
            contextMenuStrip.Items.Insert(0, tsmiRunCameraFunction);
            lvCameraFunctions.DoubleClick += TsmiRunCameraFunction_Click;

            // A play button at the start of every command: a click on it runs that command.
            components.Add(commandImages);
            commandImages.Images.Add(CreatePlayImage());
            lvCameraFunctions.SmallImageList = commandImages;
            lvCameraFunctions.MouseClick += LvCameraFunctions_MouseClick;
            lvCameraFunctions.MouseMove += (sender, e) =>
                lvCameraFunctions.Cursor = lvCameraFunctions.HitTest(e.Location).Location == ListViewHitTestLocations.Image ? Cursors.Hand : Cursors.Default;
        }

        private readonly ImageList commandImages = new ImageList { ImageSize = new System.Drawing.Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };

        [RequirePermission(CameraManagementPermissions.PTZ)]
        private void LvCameraFunctions_MouseClick(object sender, MouseEventArgs e)
        {
            var hit = lvCameraFunctions.HitTest(e.Location);
            if (e.Button != MouseButtons.Left || hit.Item == null || hit.Location != ListViewHitTestLocations.Image)
            {
                return;
            }

            permissionManager.EnsurePermissions();
            presenter.RunCameraFunction(hit.Item);
        }

        /// <summary>A green triangle pointing right.</summary>
        private static System.Drawing.Bitmap CreatePlayImage()
        {
            var bitmap = new System.Drawing.Bitmap(16, 16);
            using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
            using (var fill = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(46, 160, 67)))
            using (var outline = new System.Drawing.Pen(System.Drawing.Color.FromArgb(25, 100, 40)))
            {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var triangle = new[] { new System.Drawing.PointF(4, 2), new System.Drawing.PointF(13.5f, 8), new System.Drawing.PointF(4, 14) };
                graphics.FillPolygon(fill, triangle);
                graphics.DrawPolygon(outline, triangle);
            }
            return bitmap;
        }

        private readonly Button btnGoToPreset;

        [RequirePermission(CameraManagementPermissions.Preset)]
        private void BtnGoToPreset_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.GoToPreset((int)nudPresetNumber.Value);
        }

        /// <summary>Runs the selected custom commands (also by a double click), e.g. to try a preset URL.</summary>
        [RequirePermission(CameraManagementPermissions.PTZ)]
        private void TsmiRunCameraFunction_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.RunSelectedCameraFunctions();
        }

        /// <summary>Whether the recorder service runs, and what it does with this camera.</summary>
        private readonly Label lblRecorderStatus;

        private readonly CheckBox chkMotionPopup;

        public CheckBox ChkMotionPopup => chkMotionPopup;

        private readonly CheckBox chkRecognizePlates;

        public CheckBox ChkRecognizePlates => chkRecognizePlates;

        [RequirePermission(CameraManagementPermissions.Update)]
        private void BtnSave_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.Save();
        }

        private void BtnClose_Click(object sender, EventArgs e)
        {
            presenter.CloseForm();
        }

        private void CameraProperties_Shown(object sender, EventArgs e)
        {
            presenter = Presenter as CameraPropertiesPresenter;
            presenter.Load();
            _ = ShowRecorderStatusAsync();
        }

        /// <summary>Whether the recorder service runs, and what it does with this camera (it is set in its recorder.json, not here).</summary>
        private async Task ShowRecorderStatusAsync()
        {
            lblRecorderStatus.Text = Lng.Elem("Checking the recorder service...");
            var locator = RecorderLocator.Default;
            var status = await Task.Run(() => locator.GetStatusAsync()).ConfigureAwait(true);
            if (IsDisposed)
            {
                return;
            }

            if (status == null)
            {
                lblRecorderStatus.ForeColor = System.Drawing.Color.DarkRed;
                lblRecorderStatus.Text = locator.Find() == null
                    ? Lng.Elem("The recorder service (LiveViewRecorder) does not run: nothing is recorded, the camera windows connect to the cameras themselves.")
                    : Lng.Elem("The recorder service is set or registered, but it does not answer.");
                return;
            }

            var cameraStatus = status.Cameras.FirstOrDefault(item => item.Id == Camera?.Id);
            if (cameraStatus == null)
            {
                lblRecorderStatus.ForeColor = System.Drawing.Color.DarkOrange;
                lblRecorderStatus.Text = $"{Lng.Elem("The recorder service runs on")} {status.MachineName}, {Lng.Elem("but this camera is not in its recorder.json (with its id), so it is not recorded and the camera windows connect to it themselves.")}";
                return;
            }

            var receiving = cameraStatus.Receiving ? Lng.Elem("it receives the images of the camera") : Lng.Elem("it does not receive images from the camera now");
            lblRecorderStatus.ForeColor = cameraStatus.Recorded && !cameraStatus.Receiving ? System.Drawing.Color.DarkRed : System.Drawing.Color.DarkGreen;
            lblRecorderStatus.Text = cameraStatus.Recorded
                ? $"{Lng.Elem("The recorder service on")} {status.MachineName} {Lng.Elem(cameraStatus.Continuous ? "records this camera continuously" : "records this camera")}{(cameraStatus.ReceivingSound ? $" ({Lng.Elem("with sound")})" : String.Empty)}, {receiving}. {Lng.Elem("The images are saved to")} {cameraStatus.Folder}, {Lng.Elem("saved since its start")}: {cameraStatus.SavedImages} {Lng.Elem("images")}, {cameraStatus.SavedVideos} {Lng.Elem("videos")}."
                : $"{Lng.Elem("The recorder service on")} {status.MachineName} {Lng.Elem("does not record this camera, it only serves its stream to the camera windows")} ({Lng.Elem("viewers")}: {cameraStatus.Viewers}).";
        }

        private void BtnSearch_Click(object sender, EventArgs e)
        {
            presenter.ShowSearchCameraUrlForm();
        }

        [RequirePermission(CameraManagementPermissions.Update)]
        private void BtnFillCommands_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            _ = presenter.FillCameraFunctionsAsync();
        }

        private void BtnAdd_Click(object sender, EventArgs e)
        {
            presenter.AddNewCameraFunction();
        }

        private void TsmiDeleteCameraFunction_Click(object sender, EventArgs e)
        {
            presenter.DeleteSelectedCameraFunctions();
        }

        private void BtnExport_Click(object sender, EventArgs e)
        {
            presenter.ExportCustomFunctions();
        }

        private void BtnImport_Click(object sender, EventArgs e)
        {
            presenter.ImportCustomFunctions();
        }

        private void TbStreamUrl_TextChanged(object sender, EventArgs e)
        {
            presenter.CreateQuickResponseCode();
        }
    }
}
