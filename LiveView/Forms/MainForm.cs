using LiveView.Services.VideoServer;
using Database.Models;
using Database.Services;
using LiveView.Core.Services;
using LiveView.Interfaces;
using LiveView.Presenters;
using LiveView.Services.Coloring;
using Mtf.Controls;
using Mtf.Extensions;
using Mtf.HardwareKey;
using Mtf.LanguageService;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class MainForm : BaseView, IMainView
    {
        private MainPresenter presenter;

        public ToolStripStatusLabel TsslServerData => tsslServerData;

        public ToolStripStatusLabel TsslJoystick => tsslJoystick;

        public MtfPictureBox PbMap => pbMap;

        public Button BtnCameraPictures => btnCameraPictures;

        public ToolTip TtHint => ttHint;

        public TextBox TbUsername => tbUsername;

        public PasswordBox TbPassword => tbPassword;

        public ListView LvUserEvents => lvUserEvents;

        public void ShowUsedParts(string username)
        {
            var isLoggedIn = username != null;
            gbPrimaryLogon.Visible = !isLoggedIn;
            tsmiLogout.Visible = isLoggedIn;
            tsmiLogout.Text = $"{Lng.Elem("Logout")} ({username})";

            // The default event always exists: there is nothing to choose while it is the only one.
            var hasEvents = lvUserEvents.Items.Count > 1;
            var hasPorts = lvInputOutputPorts.Items.Count > 0 || tvInputOutputPorts.Nodes.Cast<TreeNode>().Any(root => root.Nodes.Count > 0);
            gbUserEvents.Visible = hasEvents;
            lvInputOutputPorts.Visible = splitter2.Visible = lvInputOutputPorts.Items.Count > 0;
            tvInputOutputPorts.Visible = hasPorts;
            splitter4.Visible = hasPorts && hasEvents;
            pLeft.Visible = splitter.Visible = !isLoggedIn || hasEvents || hasPorts;
            pRightBottom.Visible = splitter3.Visible = lvPortEvents.Items.Count > 0;
            pLeftBottom.PerformLayout();
            pLeft.PerformLayout();
            pMain.PerformLayout();
        }

        static MainForm()
        {
#if DEBUG
            Globals.HardwareKey = new VirtualSziltechHardwareKey();
#else
            try
            {
                Globals.HardwareKey = new SziltechHardwareKey();
            }
            catch
            {
                if (String.Equals(Environment.MachineName, "Ceronit", StringComparison.OrdinalIgnoreCase))
                {
                    Globals.HardwareKey = new VirtualSziltechHardwareKey();
                }
                else
                {
                    throw;
                }
            }
#endif
            Globals.HardwareKey.GetDescription();
        }

        public MainForm(IServiceProvider serviceProvider) : base(serviceProvider, typeof(MainPresenter))
        {
            InitializeComponent();
            tbPassword.ShowRealPasswordLength = AppConfig.GetBoolean(Database.Constants.ProtectPasswordLength);
            if (DarkMode.IsOn)
            {
                pbMap.BackColor = SystemColors.Control;
            }

            ShowUsedParts(null);
        }

        private void MainForm_Shown(object sender, EventArgs e)
        {
            presenter = Presenter as MainPresenter;
            presenter.Load();
            presenter.LoadKbd300A();
            presenter.StartWatchdog();
            presenter.AutoLogin();
            presenter.AutoLoadTemplate();
        }

        private void TsmiControlCenter_Click(object sender, EventArgs e)
        {
            // It always exists after the start, but it is not shown when it does not have to be opened with the program.
            var isShown = Globals.ControlCenter?.Visible == true;
            Globals.ControlCenter?.Close();
            Globals.ControlCenter?.Dispose();
            Globals.ControlCenter = isShown ? null : presenter.ShowForm<ControlCenter>();
        }

        // The menu items open the windows with the permission to view; the buttons of the windows require the permission to create, modify or delete.

        [RequireAnyPermission(ServerManagementPermissions.Select)]
        [RequireAnyPermission(CameraManagementPermissions.Select)]
        private void TsmiServerAndCameraManagement_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<ServerAndCameraManagement>();
        }

        [RequirePermission(GridManagementPermissions.Select)]
        private void TsmiGridManagement_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<GridManager>();
        }

        [RequirePermission(SequenceManagementPermissions.Select)]
        private void TsmiSequentialChains_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<SequentialChains>();
        }

        [RequirePermission(GridManagementPermissions.Create)]
        [RequirePermission(SequenceManagementPermissions.Create)]
        [RequirePermission(TemplateManagementPermissions.Create)]
        private void TsmiAutoCreateWizard_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<AutoCreateWizard>();
        }

        [RequirePermission(TemplateManagementPermissions.Select)]
        private void TsmiTemplates_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<Templates>();
        }

        /// <summary>Both are required: the permissions of the users are enough for the own profile, but they must not open the other users.</summary>
        [RequirePermission(UserManagementPermissions.Select)]
        [RequirePermission(GroupManagementPermissions.Select)]
        private void TsmiUserAndGroupManagement_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<UserAndGroupManagement>();
        }

        [RequirePermission(UserManagementPermissions.Select)]
        private void TsmiProfile_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<Profile>();
        }

        [RequirePermission(SettingsManagementPermissions.PersonalSettingsManagement)]

        private void TsmiPersonalOptions_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<PersonalOptionsForm>();
        }

        [RequirePermission(SettingsManagementPermissions.StaticSettingsManagement)]
        private void TsmiGeneralOptions_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<GeneralOptionsForm>();
        }

        [RequirePermission(DisplayManagementPermissions.Select)]
        private void TsmiDisplaySettings_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<DisplaySettings>();
        }

        [RequirePermission(LanguageManagementPermissions.Update)]
        private void TsmiLanguageEditor_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            AppStarter.Start(Path.Combine(Application.StartupPath, "Languages.ods"), String.Empty, presenter.Logger);
        }

        [RequirePermission(LogManagementPermissions.Select)]
        private void TsmiLogViewer_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<LogViewer>();
        }

        private void TsmiPositioningMousePointer_Click(object sender, EventArgs e)
        {
            presenter.SetCursorPosition();
        }

        [RequirePermission(SerialDeviceManagementPermissions.Select)]
        private void TsmiBarCodeReadings_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<BarcodeReadings>();
        }

        [RequireAnyPermission(CameraManagementPermissions.SyncronView | CameraManagementPermissions.Pause | CameraManagementPermissions.Play | CameraManagementPermissions.Next | CameraManagementPermissions.Previous | CameraManagementPermissions.GoTo)]
        private void TsmiSynchronView_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            if (Environment.Is64BitProcess)
            {
                _ = VideoWindowProcess.RunAsync(VideoWindows.Synchron, permissionManager.CurrentUser?.Tag.Id ?? 0);
                return;
            }

            presenter.ShowForm<SynchronView>();
        }

        [RequirePermission(IODeviceManagementPermissions.Select)]
        private void TsmiInputOutputPortsSettings_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<InputOutputPortSettings>();
        }

        [RequirePermission(CameraManagementPermissions.MotionPopupSettings)]
        private void TsmiMotionPopup_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowForm<CameraMotionSettings>();
        }

        [RequirePermission(MapManagementPermissions.Select)]
        private void TsmiMapCreator_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            _ = presenter.ShowFormWithCloseAction<MapCreator>(() => presenter.LoadFirstMap());
        }

        private void BtnCameraPictures_Click(object sender, EventArgs e)
        {
            presenter.ToggleCameraPictures();
        }

        private void TsmiAbout_Click(object sender, EventArgs e)
        {
            presenter.ShowForm<About>();
        }

        private void TsmiLicense_Click(object sender, EventArgs e)
        {
            presenter.ShowForm<LicenseForm>();
        }

        [RequirePermission(CameraManagementPermissions.OpenFullScreen)]
        [RequirePermission(CameraManagementPermissions.PTZ)]
        private void TsmiKBD300ASimulator_Click(object sender, EventArgs e)
        {
            presenter.ShowForm<KBD300ASimulator>();
        }

        [RequirePermission(ApplicationManagementPermissions.Exit)]
        private void TsmiExit_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.Exit();
        }

        private void BtnLogin_Click(object sender, EventArgs e)
        {
            presenter.Login();
        }

        private void TsmiLogout_Click(object sender, EventArgs e)
        {
            presenter.Logout();
        }

        public ToolStripMenuItem TsmiPositioningMousePointer => tsmiPositioningMousePointer;

        public IntPtr GetHandle()
        {
            return Handle;
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_HOTKEY = 0x0312;
            switch (m.Msg)
            {
                case WM_HOTKEY:
                    HandleHotkey(m);
                    break;

                default:
                    base.WndProc(ref m);
                    break;
            }
        }

        private void HandleHotkey(Message m)
        {
            switch (m.WParam.ToInt32())
            {
                case MainPresenter.HomeHotkeyId:
                    presenter?.SetCursorPosition();
                    break;

                default:
                    base.WndProc(ref m);
                    break;
            }
        }

        public void SetCursorPosition()
        {
            if (Globals.ControlCenter != null)
            {
                Cursor.Position = Globals.ControlCenter.HomeLocation;
                WinAPI.SetCursorPos(Globals.ControlCenter.HomeLocation.X, Globals.ControlCenter.HomeLocation.Y);
            }
            else
            {
                var point = new Point(Screen.PrimaryScreen.Bounds.Width / 2, Screen.PrimaryScreen.Bounds.Height / 2);
                Cursor.Position = point;
            }
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            presenter?.SetUptime();
        }

        public void SetUptime(TimeSpan osUptime, TimeSpan appUptime)
        {
            tsslOsUptime.Text = osUptime.Days < 2 ? $"{Globals.SystemUptime}: {osUptime.Days} {Globals.Day} {osUptime.Hours:D2}:{osUptime.Minutes:D2}:{osUptime.Seconds:D2}" : $"{Globals.SystemUptime}: {osUptime.Days} {Globals.Days} {osUptime.Hours:D2}:{osUptime.Minutes:D2}:{osUptime.Seconds:D2}";
            tsslUptime.Text = appUptime.Days < 2 ? $"{Globals.Uptime}: {appUptime.Days} {Globals.Day} {appUptime.Hours:D2}:{appUptime.Minutes:D2}:{appUptime.Seconds:D2}" : $"{Globals.Uptime}: {appUptime.Days} {Globals.Days} {appUptime.Hours:D2}:{appUptime.Minutes:D2}:{appUptime.Seconds:D2}";
        }

        public void SetDatabaseUsage(int percentage)
        {
            var isAccessible = percentage >= 0;
            var text = $"{Globals.DatabaseLabel}: {(isAccessible ? $"{percentage}%" : Globals.NotAccessible)}";
            if (tsbDatabaseUsage.Text == text)
            {
                return;
            }

            // The icons show 10%, 20% ... 110%.
            var iconIndex = Math.Min(Math.Max((percentage + 9) / 10 - 1, 0), ilDatabaseIcons.Images.Count - 1);
            var previousImage = tsbDatabaseUsage.Image;
            tsbDatabaseUsage.Image = isAccessible ? ilDatabaseIcons.Images[iconIndex] : null;
            previousImage?.Dispose();
            tsbDatabaseUsage.Text = text;
            tsbDatabaseUsage.ToolTipText = isAccessible ? $"{Globals.DatabaseLabel} - {Globals.DatabaseUsageLabel}: {percentage}%" : text;
        }

        [RequirePermission(EventManagementPermissions.Update)]
        private void LvUserEvents_ItemSelectionChanged(object sender, ListViewItemSelectionChangedEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ChangeEvent(e.Item.Tag as UserEvent);
        }

        [RequirePermission(ApplicationManagementPermissions.Exit)]
        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            permissionManager.EnsurePermissions();
            if (!presenter.Exit())
            {
                e.Cancel = true;
            }
            // This point is never reached - Do all exit login in the Exit function!!!
        }

        [RequirePermission(ServerManagementPermissions.Update)]
        private void TsmiVncClient_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.OpenVncClientWindow();
        }

        [RequirePermission(CameraManagementPermissions.Select)]
        private void TsmiLicensePlates_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowLicensePlates();
        }

        [RequirePermission(CameraManagementPermissions.Select)]
        private void TsmiWantedPersons_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowWantedPersons();
        }

        [RequirePermission(CameraManagementPermissions.Select)]
        private void TsmiPicture3D_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowPicture3D();
        }

        [RequirePermission(CameraManagementPermissions.Select)]
        private void TsmiFaceMatch_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowFaceMatch();
        }

        [RequirePermission(CameraManagementPermissions.Select)]
        private void TsmiPhoneCall_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowPhoneCall();
        }
    }
}
