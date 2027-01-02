using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.Controls;
using Mtf.LanguageService.Windows.Forms;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using System;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class GeneralOptionsForm : BaseView, IGeneralOptionsView
    {
        private GeneralOptionsPresenter presenter;

        public NumericUpDown NudFPS => nudFPS;

        public NumericUpDown NudRestartTemplate => nudRestartTemplate;

        public NumericUpDown NudMaximumTimeToWaitForNewPicture => nudMaximumTimeToWaitForNewPicture;

        public NumericUpDown NudMaximumDeflectionBetweenLiveViewAndRecorder => nudMaximumDeflectionBetweenLiveViewAndRecorder;

        public NumericUpDown NudStatisticMessageAfterEveryMinutes => nudStatisticMessageAfterEveryMinutes;

        public NumericUpDown NudTimeBetweenCheckVideoServers => nudTimeBetweenCheckVideoServers;

        public NumericUpDown NudMaximumTimeToWaitForAVideoServerIs => nudMaximumTimeToWaitForAVideoServerIs;

        public NumericUpDown NudWantedPersonMatchCount => nudWantedPersonMatchCount;

        public CheckBox ChkReduceSequenceUsageOfNetworkAndCPU => chkReduceSequenceUsageOfNetworkAndCPU;

        public CheckBox ChkDeblock => chkDeblock;

        public CheckBox ChkCloseSequenceApplicationOnFullScreenDisplayDevice => chkCloseSequenceApplicationOnFullScreenDisplayDevice;

        public CheckBox ChkLiveView => chkLiveView;

        public CheckBox ChkThreading => chkThreading;

        public CheckBox ChkOpenMotionPopupWhenProgramStarts => chkOpenMotionPopupWhenProgramStarts;
        
        public CheckBox ChkOpenControlCenterWhenProgramStarts => chkOpenControlCenterWhenProgramStarts;

        public CheckBox ChkStartWebServerWhenProgramStarts => chkStartWebServerWhenProgramStarts;

        public CheckBox ChkStartAgentWhenProgramStarts => chkStartAgentWhenProgramStarts;

        public CheckBox ChkShareMicrophone => chkShareMicrophone;

        public CheckBox ChkCompressPictures => chkCompressPictures;

        public CheckBox ChkHomeKeySetsMousePosition => chkHomeKeySetsMousePosition;
        
        public CheckBox ChkUseCustomNoSignalImage => chkUseCustomNoSignalImage;

        public CheckBox ChkVerboseDebugLogging => chkVerboseDebugLogging;

        public ComboBox CbKBD300ACOMPort => cbKBD300ACOMPort;

        public ComboBox CbWatchdogPort => cbWatchdogPort;

        public ComboBox CbUsers => cbUsers;

        public ComboBox CbAutoLoadedTemplate => cbAutoLoadedTemplate;

        public ComboBox CbCameraOpenedAfterLogin => cbCameraOpenedAfterLogin;

        public TextBox TbDatabaseUsage => tbDatabaseUsage;

        public TextBox TbDatabaseFolder => tbDatabaseFolder;

        public TextBox TbDataSource => tbDataSource;

        public TextBox TbUsername => tbUsername;

        public TextBox TbDatabaseName => tbDatabaseName;

        public TextBox TbPoliceDataSource => tbPoliceDataSource;

        public TextBox TbPoliceDatabaseName => tbPoliceDatabaseName;

        public MtfPictureBox PbStatus => pbStatus;

        public MtfPictureBox PbNoSignalImage => pbNoSignalImage;

        public RadioButton RbVerboseLogEveryEvents => rbVerboseLogEveryEvents;

        public RadioButton RbVerboseLogOnlyErrors => rbVerboseLogOnlyErrors;

        public FolderBrowserDialog FolderBrowserDialog => folderBrowserDialog;

        public CheckBox ChkIntegratedSecurity => chkIntegratedSecurity;

        public CheckBox ChkEncrypt => chkEncrypt;

        public CheckBox ChkPooling => chkPooling;

        public Label LblPassword => lblPassword;

        public TextBox TbPassword => tbPassword;

        public NumericUpDown NudConnectionTimeout => nudConnectionTimeout;

        public SaveFileDialog SaveFileDialog => saveFileDialog;

        public GeneralOptionsForm(IServiceProvider serviceProvider) : base(serviceProvider, typeof(GeneralOptionsPresenter))
        {
            InitializeComponent();
            AddRecorderTab();
            AddCameraStreamTab();
            AddJoystickTab();

            permissionManager.ApplyPermissionsOnControls(this);

            Translator.Translate(this);
        }

        public TextBox TbRecorderUrl { get; private set; }

        /// <summary>
        /// The recorder service on another computer (e.g. on Linux): its connection URL, from the ConnectionUrl of its registration.json.
        /// Empty: the recorder of this computer, when one runs.
        /// </summary>
        private void AddRecorderTab()
        {
            var tpRecorder = new TabPage { Name = "tpRecorder", Text = "Recorder", UseVisualStyleBackColor = true, Padding = new Padding(3) };
            var lblRecorderUrl = new Label { Name = "lblRecorderUrl", Text = "Recorder service on another computer (connection URL)", AutoSize = true, Location = new System.Drawing.Point(6, 15) };
            TbRecorderUrl = new TextBox
            {
                Name = "tbRecorderUrl",
                Location = new System.Drawing.Point(9, 36),
                Size = new System.Drawing.Size(tabControl.ClientSize.Width - 30, 23),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var lblRecorderUrlInfo = new Label
            {
                Name = "lblRecorderUrlInfo",
                Text = "Empty: the recorder service of this computer is used, when it runs. For a recorder on another computer copy the ConnectionUrl line of its registration.json " +
                    "(https://liveview:key@address:port/?sha256=hash). Which cameras it records, and where, is set in its recorder.json.",
                AutoSize = false,
                Location = new System.Drawing.Point(6, 68),
                Size = new System.Drawing.Size(tabControl.ClientSize.Width - 24, 80),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            tpRecorder.Controls.Add(lblRecorderUrl);
            tpRecorder.Controls.Add(TbRecorderUrl);
            tpRecorder.Controls.Add(lblRecorderUrlInfo);
            tabControl.Controls.Add(tpRecorder);
        }

        public TextBox TbCameraStreamPassword { get; private set; }

        /// <summary>
        /// The password the agents ask for before they send the picture of their cameras (see CameraStreamPassword).
        /// </summary>
        private void AddCameraStreamTab()
        {
            var tpCameraStreams = new TabPage { Name = "tpCameraStreams", Text = "Camera streams", UseVisualStyleBackColor = true, Padding = new Padding(3) };
            var lblCameraStreamPassword = new Label { Name = "lblCameraStreamPassword", Text = "Password of the camera streams of the agents", AutoSize = true, Location = new System.Drawing.Point(6, 15) };
            TbCameraStreamPassword = new TextBox
            {
                Name = "tbCameraStreamPassword",
                Location = new System.Drawing.Point(9, 36),
                Size = new System.Drawing.Size(tabControl.ClientSize.Width - 30, 23),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var lblCameraStreamPasswordInfo = new Label
            {
                Name = "lblCameraStreamPasswordInfo",
                Text = "An agent shares its cameras only with this password, and only with programs that know it; a Windows agent also sends its VNC password with it, " +
                    "so LiveView does not ask for that. Set it on every agent: LiveView.Agent.CameraStreamPassword in the configuration of a Windows agent, the password field of the app on a phone. " +
                    "It was made at random; if you change it (at least 8 characters), change it on the agents too and restart them.",
                AutoSize = false,
                Location = new System.Drawing.Point(6, 68),
                Size = new System.Drawing.Size(tabControl.ClientSize.Width - 24, 80),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            tpCameraStreams.Controls.Add(lblCameraStreamPassword);
            tpCameraStreams.Controls.Add(TbCameraStreamPassword);
            tpCameraStreams.Controls.Add(lblCameraStreamPasswordInfo);
            tabControl.Controls.Add(tpCameraStreams);
        }

        public Label LblJoystickCoordinates { get; private set; }

        private void AddJoystickTab()
        {
            var tpJoystick = new TabPage { Name = "tpJoystick", Text = "Joystick", UseVisualStyleBackColor = true, Padding = new Padding(3) };
            var lblCalibrateInfo = new Label
            {
                Name = "lblCalibrateInfo",
                Text = "Let go of the joystick, then calibrate it: the position where it stands becomes its middle.\r\nLiveView does this every time it starts.",
                AutoSize = false,
                Location = new System.Drawing.Point(6, 15),
                Size = new System.Drawing.Size(tabControl.ClientSize.Width - 24, 40),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var btnCalibrate = new Button { Name = "btnCalibrate", Text = "Calibrate", UseVisualStyleBackColor = true, Location = new System.Drawing.Point(9, 62), Size = new System.Drawing.Size(122, 27) };
            btnCalibrate.Click += BtnCalibrate_Click;
            LblJoystickCoordinates = new Label { Name = "lblJoystickCoordinates", AutoSize = true, Location = new System.Drawing.Point(140, 68) };
            tpJoystick.Controls.Add(lblCalibrateInfo);
            tpJoystick.Controls.Add(btnCalibrate);
            tpJoystick.Controls.Add(LblJoystickCoordinates);
            tabControl.Controls.Add(tpJoystick);
        }

        [RequirePermission(JoystickManagementPermissions.Calibrate)]
        private void BtnCalibrate_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.CalibrateJoystick();
        }

        [RequirePermission(DatabaseServerManagementPermissions.Update)]
        private void BtnChangeDatabaseDirectory_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
        }

        [RequirePermission(CameraManagementPermissions.ChangeNoSignalImage)]
        private void BtnNoSignalImageBrowse_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.SelectNoSignalImage();
        }

        [RequirePermission(SettingsManagementPermissions.UpdateStatic)]
        private void BtnSave_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.SaveSettings();
        }

        private void BtnClose_Click(object sender, EventArgs e)
        {
            presenter.CloseForm();
        }

        [RequirePermission(SettingsManagementPermissions.SelectStatic)]
        private void BtnDefault_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.LoadDefaultSettings();
        }

        [RequirePermission(SettingsManagementPermissions.SelectStatic)]
        private void BtnStandard_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.LoadStandardSettings();
        }

        [RequirePermission(SettingsManagementPermissions.SelectStatic)]
        private void GeneralOptionsForm_Shown(object sender, EventArgs e)
        {
            presenter = Presenter as GeneralOptionsPresenter;
            permissionManager.EnsurePermissions();
            presenter.Load();
        }

        private void BtnGenerateConfigFile_Click(object sender, EventArgs e)
        {
            presenter.GenerateConfigFile();
        }

        private void ChkIntegratedSecurity_CheckedChanged(object sender, EventArgs e)
        {
            presenter.ChangeIntegratedSecurity();
        }
    }
}
