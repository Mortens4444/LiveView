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
using System.IO;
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

        public ComboBox CbVideoSources => cbVideoSource;

        public Label LblVideoSources => lblVideoSource;

        public PictureBox PbStreamUrl => pbStreamUrl;

        public CheckBox ChkMotionRecording => chkMotionRecording;

        public TextBox TbMotionRecordingFolder => tbMotionRecordingFolder;

        public CameraProperties(IServiceProvider serviceProvider, Camera camera) : base(serviceProvider, typeof(CameraPropertiesPresenter))
        {
            InitializeComponent();
            tbCameraPassword.ShowRealPasswordLength = AppConfig.GetBoolean(Database.Constants.ProtectPasswordLength);
            Camera = camera;

            permissionManager.ApplyPermissionsOnControls(this);

            Translator.Translate(this);

            defaultMotionRecordingFolder = MotionRecordingOptions.FromConfig().Folder;
            tbMotionRecordingFolder.TextChanged += (sender, e) => UpdateMotionRecordingFolderInfo();
            tbCameraName.TextChanged += (sender, e) => UpdateMotionRecordingFolderInfo();

            lblRecorderStatus = new Label
            {
                Name = "lblRecorderStatus",
                AutoSize = false,
                Location = new System.Drawing.Point(6, lblMotionRecordingFolderInfo.Bottom + 12),
                Size = new System.Drawing.Size(tpMotionRecording.ClientSize.Width - 12, 60),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            tpMotionRecording.Controls.Add(lblRecorderStatus);
        }

        /// <summary>The folder of the cameras without an own folder: the one of the recorder service when it answers, else the one of this config.</summary>
        private string defaultMotionRecordingFolder;

        /// <summary>Whether the recorder service runs, and what it does with this camera.</summary>
        private readonly Label lblRecorderStatus;

        [RequirePermission(CameraManagementPermissions.Update)]
        private void BtnSave_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.Save();
            // The recorder reloads the cameras in a moment.
            _ = ShowRecorderStatusAsync(TimeSpan.FromSeconds(2));
        }

        private void BtnClose_Click(object sender, EventArgs e)
        {
            presenter.CloseForm();
        }

        private void CameraProperties_Shown(object sender, EventArgs e)
        {
            presenter = Presenter as CameraPropertiesPresenter;
            presenter.Load();
            UpdateMotionRecordingControls();
            _ = ShowRecorderStatusAsync(TimeSpan.Zero);
        }

        private async Task ShowRecorderStatusAsync(TimeSpan delay)
        {
            lblRecorderStatus.Text = Lng.Elem("Checking the recorder service...");
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay).ConfigureAwait(true);
            }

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
                    : Lng.Elem("The recorder service is registered, but it does not answer.");
                return;
            }

            if (!String.IsNullOrWhiteSpace(status.DefaultFolder))
            {
                defaultMotionRecordingFolder = status.DefaultFolder;
                UpdateMotionRecordingFolderInfo();
            }

            var cameraStatus = status.Cameras.FirstOrDefault(item => item.Id == Camera?.Id);
            if (cameraStatus == null)
            {
                lblRecorderStatus.ForeColor = System.Drawing.Color.DarkOrange;
                lblRecorderStatus.Text = $"{Lng.Elem("The recorder service runs on")} {status.MachineName}, {Lng.Elem("but it cannot read this camera: only HTTP(S) MJPEG streams are recorded.")}";
                return;
            }

            var receiving = cameraStatus.Receiving ? Lng.Elem("it receives the images of the camera") : Lng.Elem("it does not receive images from the camera now");
            lblRecorderStatus.ForeColor = cameraStatus.Recorded && !cameraStatus.Receiving ? System.Drawing.Color.DarkRed : System.Drawing.Color.DarkGreen;
            lblRecorderStatus.Text = cameraStatus.Recorded
                ? $"{Lng.Elem("The recorder service on")} {status.MachineName} {Lng.Elem("records this camera")}, {receiving}. {Lng.Elem("Images saved since its start")}: {cameraStatus.SavedImages}."
                : $"{Lng.Elem("The recorder service on")} {status.MachineName} {Lng.Elem("does not record this camera, it only serves its stream to the camera windows")} ({Lng.Elem("viewers")}: {cameraStatus.Viewers}).";
        }

        private void ChkMotionRecording_CheckedChanged(object sender, EventArgs e)
        {
            UpdateMotionRecordingControls();
        }

        private void UpdateMotionRecordingControls()
        {
            tbMotionRecordingFolder.Enabled = chkMotionRecording.Checked;
            btnBrowseMotionRecordingFolder.Enabled = chkMotionRecording.Checked;
            UpdateMotionRecordingFolderInfo();
        }

        /// <summary>
        /// Shows where the images go: every camera gets its own subfolder (named after the camera) under the folder, with a folder per day,
        /// so a folder that already ends with the camera's name gets it once more.
        /// </summary>
        private void UpdateMotionRecordingFolderInfo()
        {
            var folder = String.IsNullOrWhiteSpace(tbMotionRecordingFolder.Text) ? defaultMotionRecordingFolder : tbMotionRecordingFolder.Text.Trim();
            if (String.IsNullOrWhiteSpace(folder))
            {
                lblMotionRecordingFolderInfo.Text = Lng.Elem("Without a folder the camera is not recorded (there is no MotionRecording.Folder in the config).");
                return;
            }

            var cameraFolder = CameraMotionRecorder.GetFolderName(new Camera { Id = Camera?.Id ?? 0, CameraName = tbCameraName.Text });
            lblMotionRecordingFolderInfo.Text = $"{Lng.Elem("The images are saved to")} {Path.Combine(folder, cameraFolder, MotionRecordingRetention.DayFolderFormat)}";
        }

        private void BtnBrowseMotionRecordingFolder_Click(object sender, EventArgs e)
        {
            var folder = String.IsNullOrWhiteSpace(tbMotionRecordingFolder.Text) ? MotionRecordingOptions.FromConfig().Folder : tbMotionRecordingFolder.Text.Trim();
            folderBrowserDialog.SelectedPath = Directory.Exists(folder) ? folder : String.Empty;
            folderBrowserDialog.ShowNewFolderButton = true;
            if (folderBrowserDialog.ShowDialog(this) == DialogResult.OK)
            {
                tbMotionRecordingFolder.Text = folderBrowserDialog.SelectedPath;
            }
        }

        private void BtnSearch_Click(object sender, EventArgs e)
        {
            presenter.ShowSearchCameraUrlForm();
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
