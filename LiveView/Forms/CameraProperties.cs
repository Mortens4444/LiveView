using Database.Models;
using Database.Services;
using LiveView.Controls;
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

        public CheckBox ChkCredentialsInCode => chkCredentialsInCode;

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

            chkCredentialsInCode = new CheckBox
            {
                Name = "chkCredentialsInCode",
                Text = Lng.Elem("Put the username and the password into the code too (anyone who sees it can read them)"),
                AutoSize = true,
                Dock = DockStyle.Top,
                Padding = new Padding(3)
            };
            chkCredentialsInCode.CheckedChanged += (sender, e) => presenter.CreateQuickResponseCode();
            tpStreamUrl.Controls.Add(chkCredentialsInCode);
            pbStreamUrl.BringToFront(); // It fills what the check box leaves.
            tpStreamUrl.Enter += TpStreamUrl_Enter;

            recorderView = new RecorderCameraView(RecorderLocator.Default, camera, permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed)
            {
                Location = new System.Drawing.Point(6, lblMotionRecordingFolderInfo.Bottom + 6),
                Width = tpMotionRecording.ClientSize.Width - 12,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            tpMotionRecording.Controls.Add(recorderView);

            chkMotionPopup = new CheckBox
            {
                Name = "chkMotionPopup",
                Text = Lng.Elem("Open a popup window when the recorder service records a motion on this camera"),
                AutoSize = true,
                Location = new System.Drawing.Point(9, recorderView.Bottom + 12)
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

        private readonly RecorderCameraView recorderView;
        private readonly CheckBox chkCredentialsInCode;

        private readonly CheckBox chkMotionPopup;

        public CheckBox ChkMotionPopup => chkMotionPopup;

        private readonly CheckBox chkRecognizePlates;

        public CheckBox ChkRecognizePlates => chkRecognizePlates;

        [RequirePermission(CameraManagementPermissions.Update)]
        private async void BtnSave_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.Save();
            await presenter.SaveRecordingAsync(recorderView.SaveAsync);
        }

        private void BtnClose_Click(object sender, EventArgs e)
        {
            presenter.CloseForm();
        }

        private void CameraProperties_Shown(object sender, EventArgs e)
        {
            presenter = Presenter as CameraPropertiesPresenter;
            presenter.Load();
            _ = recorderView.LoadAsync();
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

        /// <summary>The code is made from what is on the other page now. Who may not change the camera cannot see its password here either.</summary>
        private void TpStreamUrl_Enter(object sender, EventArgs e)
        {
            chkCredentialsInCode.Enabled = CameraUrl.HasCredentialPlaceholder(tbStreamUrl.Text) && permissionManager.HasPermission(CameraManagementPermissions.Update) == AccessResult.Allowed;
            chkCredentialsInCode.Checked &= chkCredentialsInCode.Enabled;
            presenter.CreateQuickResponseCode();
        }
    }
}
