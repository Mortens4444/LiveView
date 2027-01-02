using System.Windows.Forms;

namespace LiveView.Forms
{
    partial class MainForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            var resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));
            var treeNode2 = new TreeNode("I/O Devices", 0, 0);
            tsmiGeneralOptions = new ToolStripMenuItem();
            tsmiOptions = new ToolStripMenuItem();
            tsmiPersonalOptions = new ToolStripMenuItem();
            tsmiDisplaySettings = new ToolStripMenuItem();
            tsmiProfile = new ToolStripMenuItem();
            tssSeparator4 = new ToolStripSeparator();
            tsmiUserAndGroupManagement = new ToolStripMenuItem();
            tsmiUsers = new ToolStripMenuItem();
            tsmiTemplates = new ToolStripMenuItem();
            tssSeparator3 = new ToolStripSeparator();
            tsmiAutoCreateWizard = new ToolStripMenuItem();
            tssSeparator2 = new ToolStripSeparator();
            tsmiSequentialChains = new ToolStripMenuItem();
            tsmiGridManagement = new ToolStripMenuItem();
            tssSeparator = new ToolStripSeparator();
            tsmiServerAndCameraManagement = new ToolStripMenuItem();
            btnLogin = new Button();
            tbPassword = new Mtf.Controls.PasswordBox();
            lblPassword = new Label();
            tbUsername = new TextBox();
            tsmiControlCenter = new ToolStripMenuItem();
            ttHint = new ToolTip(components);
            ilDatabaseIcons = new ImageList(components);
            tsbDatabaseUsage = new ToolStripButton();
            tsslUptime = new ToolStripStatusLabel();
            tsslSpaceHolder = new ToolStripStatusLabel();
            tsslLoggedOnUser = new ToolStripStatusLabel();
            ssStatusStrip = new StatusStrip();
            tsslServerData = new ToolStripStatusLabel();
            tsslOsUptime = new ToolStripStatusLabel();
            tsslJoystick = new ToolStripStatusLabel();
            tsmiLogout = new ToolStripMenuItem();
            tsmiExit = new ToolStripMenuItem();
            tsmiLicense = new ToolStripMenuItem();
            tsmiMain = new ToolStripMenuItem();
            tsmiAbout = new ToolStripMenuItem();
            tsmiMapCreator = new ToolStripMenuItem();
            tsmiMotionPopup = new ToolStripMenuItem();
            tsmiInputOutputPortSettings = new ToolStripMenuItem();
            tsmiSynchronView = new ToolStripMenuItem();
            tsmiBarCodeReadings = new ToolStripMenuItem();
            tsmiPositioningMousePointer = new ToolStripMenuItem();
            tsmiLogViewer = new ToolStripMenuItem();
            tsmiLanguageEditor = new ToolStripMenuItem();
            tsmiHelp = new ToolStripMenuItem();
            tsmiTools = new ToolStripMenuItem();
            tsmiKBD300ASimulator = new ToolStripMenuItem();
            tsmiVncClient = new ToolStripMenuItem();
            tsmiLicensePlates = new ToolStripMenuItem();
            tsmiWantedPersons = new ToolStripMenuItem();
            tsmiPicture3D = new ToolStripMenuItem();
            tsmiFaceMatch = new ToolStripMenuItem();
            tsmiPhoneCall = new ToolStripMenuItem();
            lblUsername = new Label();
            gbUserEvents = new GroupBox();
            lvUserEvents = new Mtf.Controls.MtfListView();
            chEventName = new ColumnHeader();
            chDescription = new ColumnHeader();
            splitter = new Splitter();
            pLeft = new Panel();
            pLeftBottom = new Panel();
            splitter4 = new Splitter();
            tvInputOutputPorts = new Mtf.Controls.MtfTreeView();
            ilInputOutputPortIcons = new ImageList(components);
            splitter2 = new Splitter();
            lvInputOutputPorts = new Mtf.Controls.MtfListView();
            chPortName = new ColumnHeader();
            chPortValue = new ColumnHeader();
            chPortDirection = new ColumnHeader();
            gbPrimaryLogon = new GroupBox();
            chInputOutputPortEventNote = new ColumnHeader();
            chInputOutputPortEventLoggedOnUser = new ColumnHeader();
            chInputOutputPortEventPortState = new ColumnHeader();
            chInputOutputPortEventPortNumber = new ColumnHeader();
            chInputOutputPortEventDevice = new ColumnHeader();
            chInputOutputPortEventDate = new ColumnHeader();
            chInputOutputPortEventId = new ColumnHeader();
            lvPortEvents = new Mtf.Controls.MtfListView();
            gbPortEvents = new GroupBox();
            splitter3 = new Splitter();
            pRightBottom = new Panel();
            pbMap = new Mtf.Controls.MtfPictureBox();
            btnCameraPictures = new Button();
            pMap = new Panel();
            pMain = new Panel();
            msMenu = new MenuStrip();
            bwCreateStatisticsMessage = new System.ComponentModel.BackgroundWorker();
            timer = new Timer(components);
            ssStatusStrip.SuspendLayout();
            gbUserEvents.SuspendLayout();
            pLeft.SuspendLayout();
            pLeftBottom.SuspendLayout();
            gbPrimaryLogon.SuspendLayout();
            gbPortEvents.SuspendLayout();
            pRightBottom.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)pbMap).BeginInit();
            pMap.SuspendLayout();
            pMain.SuspendLayout();
            msMenu.SuspendLayout();
            SuspendLayout();
            // 
            // tsmiGeneralOptions
            // 
            tsmiGeneralOptions.Enabled = false;
            tsmiGeneralOptions.Image = Properties.Resources.system_options;
            tsmiGeneralOptions.Name = "tsmiGeneralOptions";
            tsmiGeneralOptions.Size = new System.Drawing.Size(162, 22);
            tsmiGeneralOptions.Text = "General options";
            tsmiGeneralOptions.Click += TsmiGeneralOptions_Click;
            // 
            // tsmiOptions
            // 
            tsmiOptions.DropDownItems.AddRange(new ToolStripItem[] { tsmiPersonalOptions, tsmiGeneralOptions, tsmiDisplaySettings });
            tsmiOptions.Image = Properties.Resources.gear1;
            tsmiOptions.Name = "tsmiOptions";
            tsmiOptions.Size = new System.Drawing.Size(77, 20);
            tsmiOptions.Text = "Options";
            // 
            // tsmiPersonalOptions
            // 
            tsmiPersonalOptions.Enabled = false;
            tsmiPersonalOptions.Image = Properties.Resources.personal_options;
            tsmiPersonalOptions.Name = "tsmiPersonalOptions";
            tsmiPersonalOptions.Size = new System.Drawing.Size(162, 22);
            tsmiPersonalOptions.Text = "Personal options";
            tsmiPersonalOptions.Click += TsmiPersonalOptions_Click;
            // 
            // tsmiDisplaySettings
            // 
            tsmiDisplaySettings.Enabled = false;
            tsmiDisplaySettings.Image = Properties.Resources.display_settings;
            tsmiDisplaySettings.Name = "tsmiDisplaySettings";
            tsmiDisplaySettings.Size = new System.Drawing.Size(162, 22);
            tsmiDisplaySettings.Text = "Display settings";
            tsmiDisplaySettings.Click += TsmiDisplaySettings_Click;
            // 
            // tsmiProfile
            // 
            tsmiProfile.Enabled = false;
            tsmiProfile.Image = Properties.Resources.profile;
            tsmiProfile.Name = "tsmiProfile";
            tsmiProfile.Size = new System.Drawing.Size(229, 22);
            tsmiProfile.Text = "Profile";
            tsmiProfile.Click += TsmiProfile_Click;
            // 
            // tssSeparator4
            // 
            tssSeparator4.Name = "tssSeparator4";
            tssSeparator4.Size = new System.Drawing.Size(226, 6);
            // 
            // tsmiUserAndGroupManagement
            // 
            tsmiUserAndGroupManagement.Enabled = false;
            tsmiUserAndGroupManagement.Image = Properties.Resources.user_and_group_management;
            tsmiUserAndGroupManagement.Name = "tsmiUserAndGroupManagement";
            tsmiUserAndGroupManagement.Size = new System.Drawing.Size(229, 22);
            tsmiUserAndGroupManagement.Text = "User and group management";
            tsmiUserAndGroupManagement.Click += TsmiUserAndGroupManagement_Click;
            // 
            // tsmiUsers
            // 
            tsmiUsers.DropDownItems.AddRange(new ToolStripItem[] { tsmiUserAndGroupManagement, tssSeparator4, tsmiProfile });
            tsmiUsers.Image = Properties.Resources.user_and_group_management1;
            tsmiUsers.Name = "tsmiUsers";
            tsmiUsers.Size = new System.Drawing.Size(63, 20);
            tsmiUsers.Text = "Users";
            // 
            // tsmiTemplates
            // 
            tsmiTemplates.Enabled = false;
            tsmiTemplates.Image = Properties.Resources.templates;
            tsmiTemplates.Name = "tsmiTemplates";
            tsmiTemplates.Size = new System.Drawing.Size(245, 22);
            tsmiTemplates.Text = "Templates";
            tsmiTemplates.Click += TsmiTemplates_Click;
            // 
            // tssSeparator3
            // 
            tssSeparator3.Name = "tssSeparator3";
            tssSeparator3.Size = new System.Drawing.Size(242, 6);
            // 
            // tsmiAutoCreateWizard
            // 
            tsmiAutoCreateWizard.Enabled = false;
            tsmiAutoCreateWizard.Image = Properties.Resources.auto_create_wizard;
            tsmiAutoCreateWizard.Name = "tsmiAutoCreateWizard";
            tsmiAutoCreateWizard.Size = new System.Drawing.Size(245, 22);
            tsmiAutoCreateWizard.Text = "Auto create wizard";
            tsmiAutoCreateWizard.Click += TsmiAutoCreateWizard_Click;
            // 
            // tssSeparator2
            // 
            tssSeparator2.Name = "tssSeparator2";
            tssSeparator2.Size = new System.Drawing.Size(242, 6);
            // 
            // tsmiSequentialChains
            // 
            tsmiSequentialChains.Enabled = false;
            tsmiSequentialChains.Image = Properties.Resources.sequential_chains;
            tsmiSequentialChains.Name = "tsmiSequentialChains";
            tsmiSequentialChains.Size = new System.Drawing.Size(245, 22);
            tsmiSequentialChains.Text = "Sequential chains";
            tsmiSequentialChains.Click += TsmiSequentialChains_Click;
            // 
            // tsmiGridManagement
            // 
            tsmiGridManagement.Enabled = false;
            tsmiGridManagement.Image = Properties.Resources.grid_manager;
            tsmiGridManagement.Name = "tsmiGridManagement";
            tsmiGridManagement.Size = new System.Drawing.Size(245, 22);
            tsmiGridManagement.Text = "Grid management";
            tsmiGridManagement.Click += TsmiGridManagement_Click;
            // 
            // tssSeparator
            // 
            tssSeparator.Name = "tssSeparator";
            tssSeparator.Size = new System.Drawing.Size(242, 6);
            // 
            // tsmiServerAndCameraManagement
            // 
            tsmiServerAndCameraManagement.Enabled = false;
            tsmiServerAndCameraManagement.Image = Properties.Resources.server_and_camera_management;
            tsmiServerAndCameraManagement.Name = "tsmiServerAndCameraManagement";
            tsmiServerAndCameraManagement.Size = new System.Drawing.Size(245, 22);
            tsmiServerAndCameraManagement.Text = "Server and camera management";
            tsmiServerAndCameraManagement.Click += TsmiServerAndCameraManagement_Click;
            // 
            // btnLogin
            // 
            btnLogin.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            btnLogin.Location = new System.Drawing.Point(7, 126);
            btnLogin.Margin = new Padding(4, 3, 4, 3);
            btnLogin.Name = "btnLogin";
            btnLogin.Size = new System.Drawing.Size(234, 27);
            btnLogin.TabIndex = 18;
            btnLogin.Text = "Login";
            btnLogin.UseVisualStyleBackColor = true;
            btnLogin.Click += BtnLogin_Click;
            // 
            // tbPassword
            // 
            tbPassword.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            tbPassword.BackColor = System.Drawing.Color.FromArgb(224, 224, 224);
            tbPassword.Location = new System.Drawing.Point(7, 97);
            tbPassword.Margin = new Padding(4, 3, 4, 3);
            tbPassword.MaxLength = 100;
            tbPassword.Name = "tbPassword";
            tbPassword.Password = "";
            tbPassword.PasswordChar = '*';
            tbPassword.ShowRealPasswordLength = true;
            tbPassword.Size = new System.Drawing.Size(234, 23);
            tbPassword.TabIndex = 17;
            // 
            // lblPassword
            // 
            lblPassword.AutoSize = true;
            lblPassword.Location = new System.Drawing.Point(4, 75);
            lblPassword.Margin = new Padding(4, 0, 4, 0);
            lblPassword.Name = "lblPassword";
            lblPassword.Size = new System.Drawing.Size(57, 15);
            lblPassword.TabIndex = 16;
            lblPassword.Text = "Password";
            // 
            // tbUsername
            // 
            tbUsername.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            tbUsername.BackColor = System.Drawing.Color.FromArgb(224, 224, 224);
            tbUsername.Location = new System.Drawing.Point(7, 46);
            tbUsername.Margin = new Padding(4, 3, 4, 3);
            tbUsername.MaxLength = 100;
            tbUsername.Name = "tbUsername";
            tbUsername.Size = new System.Drawing.Size(234, 23);
            tbUsername.TabIndex = 15;
            // 
            // tsmiControlCenter
            // 
            tsmiControlCenter.Image = Properties.Resources.control_center;
            tsmiControlCenter.Name = "tsmiControlCenter";
            tsmiControlCenter.Size = new System.Drawing.Size(111, 20);
            tsmiControlCenter.Text = "Control center";
            tsmiControlCenter.Click += TsmiControlCenter_Click;
            // 
            // ilDatabaseIcons
            // 
            ilDatabaseIcons.ColorDepth = ColorDepth.Depth8Bit;
            ilDatabaseIcons.ImageStream = (ImageListStreamer)resources.GetObject("ilDatabaseIcons.ImageStream");
            ilDatabaseIcons.TransparentColor = System.Drawing.Color.Transparent;
            ilDatabaseIcons.Images.SetKeyName(0, "database_10.ico");
            ilDatabaseIcons.Images.SetKeyName(1, "database_20.ico");
            ilDatabaseIcons.Images.SetKeyName(2, "database_30.ico");
            ilDatabaseIcons.Images.SetKeyName(3, "database_40.ico");
            ilDatabaseIcons.Images.SetKeyName(4, "database_50.ico");
            ilDatabaseIcons.Images.SetKeyName(5, "database_60.ico");
            ilDatabaseIcons.Images.SetKeyName(6, "database_70.ico");
            ilDatabaseIcons.Images.SetKeyName(7, "database_80.ico");
            ilDatabaseIcons.Images.SetKeyName(8, "database_90.ico");
            ilDatabaseIcons.Images.SetKeyName(9, "database_100.ico");
            ilDatabaseIcons.Images.SetKeyName(10, "database_110.ico");
            // 
            // tsbDatabaseUsage
            // 
            tsbDatabaseUsage.Checked = true;
            tsbDatabaseUsage.CheckState = CheckState.Checked;
            tsbDatabaseUsage.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
            tsbDatabaseUsage.ImageTransparentColor = System.Drawing.Color.Magenta;
            tsbDatabaseUsage.Name = "tsbDatabaseUsage";
            tsbDatabaseUsage.Size = new System.Drawing.Size(87, 20);
            tsbDatabaseUsage.Text = "Not accessible";
            // 
            // tsslUptime
            // 
            tsslUptime.Name = "tsslUptime";
            tsslUptime.Size = new System.Drawing.Size(125, 17);
            tsslUptime.Text = "Uptime: 0 day 00:00:00";
            // 
            // tsslSpaceHolder
            // 
            tsslSpaceHolder.Name = "tsslSpaceHolder";
            tsslSpaceHolder.Size = new System.Drawing.Size(0, 17);
            tsslSpaceHolder.Spring = true;
            // 
            // tsslLoggedOnUser
            // 
            tsslLoggedOnUser.Name = "tsslLoggedOnUser";
            tsslLoggedOnUser.Size = new System.Drawing.Size(145, 17);
            tsslLoggedOnUser.Text = "There's no logged in users";
            tsslLoggedOnUser.Visible = false;
            // 
            // ssStatusStrip
            // 
            ssStatusStrip.Items.AddRange(new ToolStripItem[] { tsslLoggedOnUser, tsslSpaceHolder, tsslUptime, tsbDatabaseUsage, tsslServerData, tsslOsUptime, tsslJoystick });
            ssStatusStrip.LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow;
            ssStatusStrip.Location = new System.Drawing.Point(0, 675);
            ssStatusStrip.Name = "ssStatusStrip";
            ssStatusStrip.Padding = new Padding(1, 0, 16, 0);
            ssStatusStrip.ShowItemToolTips = true;
            ssStatusStrip.Size = new System.Drawing.Size(1186, 22);
            ssStatusStrip.TabIndex = 3;
            ssStatusStrip.Text = "statusStrip1";
            // 
            // tsslServerData
            // 
            tsslServerData.Name = "tsslServerData";
            tsslServerData.Size = new System.Drawing.Size(85, 17);
            tsslServerData.Text = "IP address:Port";
            // 
            // tsslOsUptime
            // 
            tsslOsUptime.Alignment = ToolStripItemAlignment.Right;
            tsslOsUptime.Name = "tsslOsUptime";
            tsslOsUptime.Size = new System.Drawing.Size(165, 17);
            tsslOsUptime.Text = "System uptime: 0 day 00:00:00";
            // 
            // tsslJoystick
            // 
            tsslJoystick.Name = "tsslJoystick";
            tsslJoystick.Size = new System.Drawing.Size(48, 17);
            tsslJoystick.Text = "Joystick";
            // 
            // tsmiLogout
            // 
            tsmiLogout.Name = "tsmiLogout";
            tsmiLogout.Size = new System.Drawing.Size(57, 20);
            tsmiLogout.Text = "Logout";
            tsmiLogout.Visible = false;
            tsmiLogout.Click += TsmiLogout_Click;
            // 
            // tsmiExit
            // 
            tsmiExit.Alignment = ToolStripItemAlignment.Right;
            tsmiExit.Image = Properties.Resources.exit;
            tsmiExit.Name = "tsmiExit";
            tsmiExit.Size = new System.Drawing.Size(53, 20);
            tsmiExit.Text = "Exit";
            tsmiExit.Click += TsmiExit_Click;
            // 
            // tsmiLicense
            // 
            tsmiLicense.Image = Properties.Resources.license_form;
            tsmiLicense.Name = "tsmiLicense";
            tsmiLicense.Size = new System.Drawing.Size(113, 22);
            tsmiLicense.Text = "License";
            tsmiLicense.Click += TsmiLicense_Click;
            // 
            // tsmiMain
            // 
            tsmiMain.DropDownItems.AddRange(new ToolStripItem[] { tsmiServerAndCameraManagement, tssSeparator, tsmiGridManagement, tsmiSequentialChains, tssSeparator2, tsmiAutoCreateWizard, tssSeparator3, tsmiTemplates });
            tsmiMain.Image = Properties.Resources.eye;
            tsmiMain.Name = "tsmiMain";
            tsmiMain.Size = new System.Drawing.Size(62, 20);
            tsmiMain.Text = "Main";
            // 
            // tsmiAbout
            // 
            tsmiAbout.Image = Properties.Resources.about;
            tsmiAbout.Name = "tsmiAbout";
            tsmiAbout.Size = new System.Drawing.Size(113, 22);
            tsmiAbout.Text = "About";
            tsmiAbout.Click += TsmiAbout_Click;
            // 
            // tsmiMapCreator
            // 
            tsmiMapCreator.Enabled = false;
            tsmiMapCreator.Image = Properties.Resources.map_creator;
            tsmiMapCreator.Name = "tsmiMapCreator";
            tsmiMapCreator.Size = new System.Drawing.Size(215, 22);
            tsmiMapCreator.Text = "Map creator";
            tsmiMapCreator.Click += TsmiMapCreator_Click;
            // 
            // tsmiMotionPopup
            // 
            tsmiMotionPopup.Enabled = false;
            tsmiMotionPopup.Image = Properties.Resources.camera_motion_options;
            tsmiMotionPopup.Name = "tsmiMotionPopup";
            tsmiMotionPopup.Size = new System.Drawing.Size(215, 22);
            tsmiMotionPopup.Text = "Motion popup";
            tsmiMotionPopup.Click += TsmiMotionPopup_Click;
            // 
            // tsmiInputOutputPortsSettings
            // 
            tsmiInputOutputPortSettings.Enabled = false;
            tsmiInputOutputPortSettings.Image = Properties.Resources.io_port_settings;
            tsmiInputOutputPortSettings.Name = "tsmiInputOutputPortsSettings";
            tsmiInputOutputPortSettings.Size = new System.Drawing.Size(215, 22);
            tsmiInputOutputPortSettings.Text = "I/O ports' settings";
            tsmiInputOutputPortSettings.Click += TsmiInputOutputPortsSettings_Click;
            // 
            // tsmiSynchronView
            // 
            tsmiSynchronView.Enabled = false;
            tsmiSynchronView.Image = Properties.Resources.syncron_view;
            tsmiSynchronView.Name = "tsmiSynchronView";
            tsmiSynchronView.Size = new System.Drawing.Size(215, 22);
            tsmiSynchronView.Text = "Synchron view";
            tsmiSynchronView.Click += TsmiSynchronView_Click;
            // 
            // tsmiBarCodeReadings
            // 
            tsmiBarCodeReadings.Enabled = false;
            tsmiBarCodeReadings.Image = Properties.Resources.barcode_readings;
            tsmiBarCodeReadings.Name = "tsmiBarCodeReadings";
            tsmiBarCodeReadings.Size = new System.Drawing.Size(215, 22);
            tsmiBarCodeReadings.Text = "Bar code readings";
            tsmiBarCodeReadings.Click += TsmiBarCodeReadings_Click;
            // 
            // tsmiPositioningMousePointer
            // 
            tsmiPositioningMousePointer.Image = (System.Drawing.Image)resources.GetObject("tsmiPositioningMousePointer.Image");
            tsmiPositioningMousePointer.Name = "tsmiPositioningMousePointer";
            tsmiPositioningMousePointer.Size = new System.Drawing.Size(215, 22);
            tsmiPositioningMousePointer.Text = "Set mouse position";
            tsmiPositioningMousePointer.Click += TsmiPositioningMousePointer_Click;
            // 
            // tsmiLogViewer
            // 
            tsmiLogViewer.Enabled = false;
            tsmiLogViewer.Image = Properties.Resources.log_viewer;
            tsmiLogViewer.Name = "tsmiLogViewer";
            tsmiLogViewer.Size = new System.Drawing.Size(215, 22);
            tsmiLogViewer.Text = "Log viewer";
            tsmiLogViewer.Click += TsmiLogViewer_Click;
            // 
            // tsmiLanguageEditor
            // 
            tsmiLanguageEditor.Enabled = false;
            tsmiLanguageEditor.Image = Properties.Resources.table;
            tsmiLanguageEditor.Name = "tsmiLanguageEditor";
            tsmiLanguageEditor.Size = new System.Drawing.Size(215, 22);
            tsmiLanguageEditor.Text = "Language editor";
            tsmiLanguageEditor.Click += TsmiLanguageEditor_Click;
            // 
            // tsmiHelp
            // 
            tsmiHelp.DropDownItems.AddRange(new ToolStripItem[] { tsmiAbout, tsmiLicense });
            tsmiHelp.Image = Properties.Resources.help;
            tsmiHelp.Name = "tsmiHelp";
            tsmiHelp.Size = new System.Drawing.Size(60, 20);
            tsmiHelp.Text = "Help";
            // 
            // tsmiTools
            // 
            tsmiTools.DropDownItems.AddRange(new ToolStripItem[] { tsmiLanguageEditor, tsmiLogViewer, tsmiPositioningMousePointer, tsmiBarCodeReadings, tsmiSynchronView, tsmiInputOutputPortSettings, tsmiMotionPopup, tsmiMapCreator, tsmiKBD300ASimulator, tsmiVncClient, tsmiLicensePlates, tsmiWantedPersons, tsmiPicture3D, tsmiFaceMatch, tsmiPhoneCall });
            tsmiTools.Image = (System.Drawing.Image)resources.GetObject("tsmiTools.Image");
            tsmiTools.Name = "tsmiTools";
            tsmiTools.Size = new System.Drawing.Size(63, 20);
            tsmiTools.Text = "Tools";
            // 
            // tsmiKBD300ASimulator
            // 
            tsmiKBD300ASimulator.Enabled = false;
            tsmiKBD300ASimulator.Image = Properties.Resources.Kbd300ASimulator;
            tsmiKBD300ASimulator.Name = "tsmiKBD300ASimulator";
            tsmiKBD300ASimulator.Size = new System.Drawing.Size(215, 22);
            tsmiKBD300ASimulator.Text = "KBD300A Simulator";
            tsmiKBD300ASimulator.Click += TsmiKBD300ASimulator_Click;
            // 
            // tsmiVncClient
            // 
            tsmiVncClient.Image = Properties.Resources.vnc;
            tsmiVncClient.Name = "tsmiVncClient";
            tsmiVncClient.Size = new System.Drawing.Size(215, 22);
            tsmiVncClient.Text = "VNC client";
            tsmiVncClient.Click += TsmiVncClient_Click;
            // 
            // tsmiLicensePlates
            // 
            tsmiLicensePlates.Image = Properties.Resources.license_plate;
            tsmiLicensePlates.Name = "tsmiLicensePlates";
            tsmiLicensePlates.Size = new System.Drawing.Size(215, 22);
            tsmiLicensePlates.Text = "License plate recognition";
            tsmiLicensePlates.Click += TsmiLicensePlates_Click;
            // 
            // tsmiWantedPersons
            // 
            tsmiWantedPersons.Image = Properties.Resources.magnifier;
            tsmiWantedPersons.Name = "tsmiWantedPersons";
            tsmiWantedPersons.Size = new System.Drawing.Size(215, 22);
            tsmiWantedPersons.Text = "Wanted persons";
            tsmiWantedPersons.Click += TsmiWantedPersons_Click;
            // 
            // tsmiPicture3D
            // 
            tsmiPicture3D.Image = Properties.Resources.map_creator;
            tsmiPicture3D.Name = "tsmiPicture3D";
            tsmiPicture3D.Size = new System.Drawing.Size(215, 22);
            tsmiPicture3D.Text = "3D picture";
            tsmiPicture3D.Click += TsmiPicture3D_Click;
            // 
            // tsmiFaceMatch
            // 
            tsmiFaceMatch.Image = Properties.Resources.magnifier;
            tsmiFaceMatch.Name = "tsmiFaceMatch";
            tsmiFaceMatch.Size = new System.Drawing.Size(215, 22);
            tsmiFaceMatch.Text = "Face match";
            tsmiFaceMatch.Click += TsmiFaceMatch_Click;
            // 
            // tsmiPhoneCall
            // 
            tsmiPhoneCall.Image = Properties.Resources.phone_call;
            tsmiPhoneCall.Name = "tsmiPhoneCall";
            tsmiPhoneCall.Size = new System.Drawing.Size(215, 22);
            tsmiPhoneCall.Text = "Phone call";
            tsmiPhoneCall.Click += TsmiPhoneCall_Click;
            // 
            // lblUsername
            // 
            lblUsername.AutoSize = true;
            lblUsername.Location = new System.Drawing.Point(4, 24);
            lblUsername.Margin = new Padding(4, 0, 4, 0);
            lblUsername.Name = "lblUsername";
            lblUsername.Size = new System.Drawing.Size(60, 15);
            lblUsername.TabIndex = 14;
            lblUsername.Text = "Username";
            // 
            // gbUserEvents
            // 
            gbUserEvents.Controls.Add(lvUserEvents);
            gbUserEvents.Dock = DockStyle.Fill;
            gbUserEvents.Location = new System.Drawing.Point(0, 269);
            gbUserEvents.Margin = new Padding(4, 3, 4, 3);
            gbUserEvents.Name = "gbUserEvents";
            gbUserEvents.Padding = new Padding(4, 3, 4, 3);
            gbUserEvents.Size = new System.Drawing.Size(253, 221);
            gbUserEvents.TabIndex = 14;
            gbUserEvents.TabStop = false;
            gbUserEvents.Text = "Choose the active event";
            // 
            // lvUserEvents
            // 
            lvUserEvents.AlternatingColorEven = System.Drawing.Color.LightBlue;
            lvUserEvents.AlternatingColorOdd = System.Drawing.SystemColors.Window;
            lvUserEvents.AlternatingColorsAreInUse = true;
            lvUserEvents.AlternatingPairColorEven = System.Drawing.Color.LightSeaGreen;
            lvUserEvents.AlternatingPairColorOdd = System.Drawing.Color.CadetBlue;
            lvUserEvents.BackColor = System.Drawing.Color.Silver;
            lvUserEvents.Columns.AddRange(new ColumnHeader[] { chEventName, chDescription });
            lvUserEvents.CompactView = false;
            lvUserEvents.Dock = DockStyle.Fill;
            lvUserEvents.Enabled = false;
            lvUserEvents.EnsureLastItemIsVisible = false;
            lvUserEvents.FirstItemIsGray = false;
            lvUserEvents.FullRowSelect = true;
            lvUserEvents.Location = new System.Drawing.Point(4, 19);
            lvUserEvents.Margin = new Padding(4, 3, 4, 3);
            lvUserEvents.MultiSelect = false;
            lvUserEvents.Name = "lvUserEvents";
            lvUserEvents.OwnerDraw = true;
            lvUserEvents.ReadonlyCheckboxes = false;
            lvUserEvents.SameItemsColorEven = System.Drawing.Color.DarkOrange;
            lvUserEvents.SameItemsColorOdd = System.Drawing.Color.LightSalmon;
            lvUserEvents.Size = new System.Drawing.Size(245, 199);
            lvUserEvents.TabIndex = 0;
            lvUserEvents.UseCompatibleStateImageBehavior = false;
            lvUserEvents.View = View.Details;
            lvUserEvents.ItemSelectionChanged += LvUserEvents_ItemSelectionChanged;
            // 
            // chEventName
            // 
            chEventName.Text = "Event name";
            chEventName.Width = 77;
            // 
            // chDescription
            // 
            chDescription.Text = "Description";
            chDescription.Width = 130;
            // 
            // splitter
            // 
            splitter.BackColor = System.Drawing.SystemColors.ControlDark;
            splitter.Location = new System.Drawing.Point(253, 24);
            splitter.Margin = new Padding(4, 3, 4, 3);
            splitter.Name = "splitter";
            splitter.Size = new System.Drawing.Size(4, 651);
            splitter.TabIndex = 6;
            splitter.TabStop = false;
            // 
            // pLeft
            // 
            pLeft.Controls.Add(pLeftBottom);
            pLeft.Controls.Add(gbPrimaryLogon);
            pLeft.Dock = DockStyle.Left;
            pLeft.Location = new System.Drawing.Point(0, 24);
            pLeft.Margin = new Padding(4, 3, 4, 3);
            pLeft.Name = "pLeft";
            pLeft.Size = new System.Drawing.Size(253, 651);
            pLeft.TabIndex = 5;
            // 
            // pLeftBottom
            // 
            pLeftBottom.Controls.Add(gbUserEvents);
            pLeftBottom.Controls.Add(splitter4);
            pLeftBottom.Controls.Add(tvInputOutputPorts);
            pLeftBottom.Controls.Add(splitter2);
            pLeftBottom.Controls.Add(lvInputOutputPorts);
            pLeftBottom.Dock = DockStyle.Fill;
            pLeftBottom.Location = new System.Drawing.Point(0, 161);
            pLeftBottom.Margin = new Padding(4, 3, 4, 3);
            pLeftBottom.Name = "pLeftBottom";
            pLeftBottom.Size = new System.Drawing.Size(253, 490);
            pLeftBottom.TabIndex = 13;
            // 
            // splitter4
            // 
            splitter4.Dock = DockStyle.Top;
            splitter4.Location = new System.Drawing.Point(0, 266);
            splitter4.Margin = new Padding(4, 3, 4, 3);
            splitter4.Name = "splitter4";
            splitter4.Size = new System.Drawing.Size(253, 3);
            splitter4.TabIndex = 4;
            splitter4.TabStop = false;
            // 
            // tvInputOutputPorts
            // 
            tvInputOutputPorts.BackColor = System.Drawing.Color.Silver;
            tvInputOutputPorts.CheckBoxBackground = System.Drawing.SystemColors.Window;
            tvInputOutputPorts.Dock = DockStyle.Top;
            tvInputOutputPorts.DrawDefaultImageToNodes = true;
            tvInputOutputPorts.HideSelection = false;
            tvInputOutputPorts.ImageIndex = 0;
            tvInputOutputPorts.ImageList = ilInputOutputPortIcons;
            tvInputOutputPorts.LineStyle = System.Drawing.Drawing2D.DashStyle.Dot;
            tvInputOutputPorts.Location = new System.Drawing.Point(0, 80);
            tvInputOutputPorts.Margin = new Padding(4, 3, 4, 3);
            tvInputOutputPorts.MultiSelect = false;
            tvInputOutputPorts.Name = "tvInputOutputPorts";
            treeNode2.ImageIndex = 0;
            treeNode2.Name = "InputOutput_Devices";
            treeNode2.SelectedImageIndex = 0;
            treeNode2.Text = "I/O Devices";
            tvInputOutputPorts.Nodes.AddRange(new TreeNode[] { treeNode2 });
            tvInputOutputPorts.SelectedImageIndex = 0;
            tvInputOutputPorts.ShowPlusMinusOnRootNodes = true;
            tvInputOutputPorts.Size = new System.Drawing.Size(253, 186);
            tvInputOutputPorts.StateImageList = ilInputOutputPortIcons;
            tvInputOutputPorts.StateImageOrCheckBoxOnLeft = false;
            tvInputOutputPorts.TabIndex = 3;
            tvInputOutputPorts.TickColor = System.Drawing.Color.Green;
            // 
            // ilInputOutputPortIcons
            // 
            ilInputOutputPortIcons.ColorDepth = ColorDepth.Depth8Bit;
            ilInputOutputPortIcons.ImageStream = (ImageListStreamer)resources.GetObject("ilInputOutputPortIcons.ImageStream");
            ilInputOutputPortIcons.TransparentColor = System.Drawing.Color.Transparent;
            ilInputOutputPortIcons.Images.SetKeyName(0, "app.ico");
            ilInputOutputPortIcons.Images.SetKeyName(1, "0.ico");
            ilInputOutputPortIcons.Images.SetKeyName(2, "1.ico");
            ilInputOutputPortIcons.Images.SetKeyName(3, "in.ico");
            ilInputOutputPortIcons.Images.SetKeyName(4, "out.ico");
            // 
            // splitter2
            // 
            splitter2.Dock = DockStyle.Top;
            splitter2.Location = new System.Drawing.Point(0, 77);
            splitter2.Margin = new Padding(4, 3, 4, 3);
            splitter2.Name = "splitter2";
            splitter2.Size = new System.Drawing.Size(253, 3);
            splitter2.TabIndex = 2;
            splitter2.TabStop = false;
            // 
            // lvInputOutputPorts
            // 
            lvInputOutputPorts.AlternatingColorEven = System.Drawing.Color.LightBlue;
            lvInputOutputPorts.AlternatingColorOdd = System.Drawing.SystemColors.Window;
            lvInputOutputPorts.AlternatingColorsAreInUse = true;
            lvInputOutputPorts.AlternatingPairColorEven = System.Drawing.Color.LightSeaGreen;
            lvInputOutputPorts.AlternatingPairColorOdd = System.Drawing.Color.CadetBlue;
            lvInputOutputPorts.BackColor = System.Drawing.Color.Silver;
            lvInputOutputPorts.Columns.AddRange(new ColumnHeader[] { chPortName, chPortValue, chPortDirection });
            lvInputOutputPorts.CompactView = false;
            lvInputOutputPorts.Dock = DockStyle.Top;
            lvInputOutputPorts.EnsureLastItemIsVisible = false;
            lvInputOutputPorts.FirstItemIsGray = false;
            lvInputOutputPorts.FullRowSelect = true;
            lvInputOutputPorts.Location = new System.Drawing.Point(0, 0);
            lvInputOutputPorts.Margin = new Padding(4, 3, 4, 3);
            lvInputOutputPorts.Name = "lvInputOutputPorts";
            lvInputOutputPorts.OwnerDraw = true;
            lvInputOutputPorts.ReadonlyCheckboxes = false;
            lvInputOutputPorts.SameItemsColorEven = System.Drawing.Color.DarkOrange;
            lvInputOutputPorts.SameItemsColorOdd = System.Drawing.Color.LightSalmon;
            lvInputOutputPorts.Size = new System.Drawing.Size(253, 77);
            lvInputOutputPorts.TabIndex = 1;
            lvInputOutputPorts.UseCompatibleStateImageBehavior = false;
            lvInputOutputPorts.View = View.Details;
            lvInputOutputPorts.Visible = false;
            // 
            // chPortName
            // 
            chPortName.Text = "Port name";
            chPortName.Width = 106;
            // 
            // chPortValue
            // 
            chPortValue.Text = "Value";
            // 
            // chPortDirection
            // 
            chPortDirection.Text = "Direction";
            // 
            // gbPrimaryLogon
            // 
            gbPrimaryLogon.BackColor = System.Drawing.Color.Silver;
            gbPrimaryLogon.Controls.Add(btnLogin);
            gbPrimaryLogon.Controls.Add(tbPassword);
            gbPrimaryLogon.Controls.Add(lblPassword);
            gbPrimaryLogon.Controls.Add(tbUsername);
            gbPrimaryLogon.Controls.Add(lblUsername);
            gbPrimaryLogon.Dock = DockStyle.Top;
            gbPrimaryLogon.Location = new System.Drawing.Point(0, 0);
            gbPrimaryLogon.Margin = new Padding(4, 3, 4, 3);
            gbPrimaryLogon.Name = "gbPrimaryLogon";
            gbPrimaryLogon.Padding = new Padding(4, 3, 4, 3);
            gbPrimaryLogon.Size = new System.Drawing.Size(253, 161);
            gbPrimaryLogon.TabIndex = 6;
            gbPrimaryLogon.TabStop = false;
            gbPrimaryLogon.Text = "Primary login";
            // 
            // chInputOutputPortEventNote
            // 
            chInputOutputPortEventNote.Text = "Note";
            chInputOutputPortEventNote.Width = 200;
            // 
            // chInputOutputPortEventLoggedOnUser
            // 
            chInputOutputPortEventLoggedOnUser.Text = "Logged in user";
            chInputOutputPortEventLoggedOnUser.Width = 215;
            // 
            // chInputOutputPortEventPortState
            // 
            chInputOutputPortEventPortState.Text = "State";
            chInputOutputPortEventPortState.Width = 56;
            // 
            // chInputOutputPortEventPortNumber
            // 
            chInputOutputPortEventPortNumber.Text = "Port number";
            chInputOutputPortEventPortNumber.Width = 70;
            // 
            // chInputOutputPortEventDevice
            // 
            chInputOutputPortEventDevice.Text = "I/O device";
            chInputOutputPortEventDevice.Width = 73;
            // 
            // chInputOutputPortEventDate
            // 
            chInputOutputPortEventDate.Text = "Date";
            chInputOutputPortEventDate.Width = 114;
            // 
            // chInputOutputPortEventID
            // 
            chInputOutputPortEventId.Text = "ID";
            chInputOutputPortEventId.Width = 56;
            // 
            // lvPortEvents
            // 
            lvPortEvents.AlternatingColorEven = System.Drawing.Color.LightBlue;
            lvPortEvents.AlternatingColorOdd = System.Drawing.SystemColors.Window;
            lvPortEvents.AlternatingColorsAreInUse = true;
            lvPortEvents.AlternatingPairColorEven = System.Drawing.Color.LightSeaGreen;
            lvPortEvents.AlternatingPairColorOdd = System.Drawing.Color.CadetBlue;
            lvPortEvents.BackColor = System.Drawing.Color.Silver;
            lvPortEvents.Columns.AddRange(new ColumnHeader[] { chInputOutputPortEventId, chInputOutputPortEventDate, chInputOutputPortEventDevice, chInputOutputPortEventPortNumber, chInputOutputPortEventPortState, chInputOutputPortEventLoggedOnUser, chInputOutputPortEventNote });
            lvPortEvents.CompactView = false;
            lvPortEvents.Dock = DockStyle.Fill;
            lvPortEvents.EnsureLastItemIsVisible = false;
            lvPortEvents.FirstItemIsGray = false;
            lvPortEvents.FullRowSelect = true;
            lvPortEvents.Location = new System.Drawing.Point(4, 19);
            lvPortEvents.Margin = new Padding(4, 3, 4, 3);
            lvPortEvents.Name = "lvPortEvents";
            lvPortEvents.OwnerDraw = true;
            lvPortEvents.ReadonlyCheckboxes = false;
            lvPortEvents.SameItemsColorEven = System.Drawing.Color.DarkOrange;
            lvPortEvents.SameItemsColorOdd = System.Drawing.Color.LightSalmon;
            lvPortEvents.Size = new System.Drawing.Size(921, 142);
            lvPortEvents.TabIndex = 1;
            lvPortEvents.UseCompatibleStateImageBehavior = false;
            lvPortEvents.View = View.Details;
            // 
            // gb_PortEvents
            // 
            gbPortEvents.Controls.Add(lvPortEvents);
            gbPortEvents.Dock = DockStyle.Fill;
            gbPortEvents.Location = new System.Drawing.Point(0, 0);
            gbPortEvents.Margin = new Padding(4, 3, 4, 3);
            gbPortEvents.Name = "gb_PortEvents";
            gbPortEvents.Padding = new Padding(4, 3, 4, 3);
            gbPortEvents.Size = new System.Drawing.Size(929, 164);
            gbPortEvents.TabIndex = 0;
            gbPortEvents.TabStop = false;
            // 
            // splitter3
            // 
            splitter3.BackColor = System.Drawing.SystemColors.ControlDark;
            splitter3.Dock = DockStyle.Bottom;
            splitter3.Location = new System.Drawing.Point(257, 508);
            splitter3.Margin = new Padding(4, 3, 4, 3);
            splitter3.Name = "splitter3";
            splitter3.Size = new System.Drawing.Size(929, 3);
            splitter3.TabIndex = 10;
            splitter3.TabStop = false;
            // 
            // pRightBottom
            // 
            pRightBottom.Controls.Add(gbPortEvents);
            pRightBottom.Dock = DockStyle.Bottom;
            pRightBottom.Location = new System.Drawing.Point(257, 511);
            pRightBottom.Margin = new Padding(4, 3, 4, 3);
            pRightBottom.Name = "pRightBottom";
            pRightBottom.Size = new System.Drawing.Size(929, 164);
            pRightBottom.TabIndex = 9;
            // 
            // pbMap
            // 
            pbMap.BackColor = System.Drawing.Color.Silver;
            pbMap.BackgroundImageLayout = ImageLayout.Zoom;
            pbMap.BackgroundPaintDebounceIntervalInMs = 0;
            pbMap.Dock = DockStyle.Fill;
            pbMap.Image = Properties.Resources.IPVS47;
            pbMap.Location = new System.Drawing.Point(0, 0);
            pbMap.Margin = new Padding(4, 3, 4, 3);
            pbMap.Name = "pbMap";
            pbMap.OriginalSize = new System.Drawing.Size(328, 248);
            pbMap.PaintDebounceIntervalInMs = 0;
            pbMap.RepositioningAndResizingControlsOnResize = true;
            pbMap.ResizeDebounceIntervalInMs = 0;
            pbMap.ShowPaintErrors = false;
            pbMap.ShowResizeErrors = false;
            pbMap.Size = new System.Drawing.Size(929, 484);
            pbMap.SizeMode = PictureBoxSizeMode.Zoom;
            pbMap.TabIndex = 0;
            pbMap.TabStop = false;
            // 
            // btnCameraPictures
            // 
            btnCameraPictures.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnCameraPictures.Location = new System.Drawing.Point(745, 6);
            btnCameraPictures.Margin = new Padding(4, 3, 4, 3);
            btnCameraPictures.Name = "btnCameraPictures";
            btnCameraPictures.Size = new System.Drawing.Size(178, 27);
            btnCameraPictures.TabIndex = 1;
            btnCameraPictures.Text = "Show all camera pictures";
            btnCameraPictures.UseVisualStyleBackColor = true;
            btnCameraPictures.Visible = false;
            btnCameraPictures.Click += BtnCameraPictures_Click;
            // 
            // pMap
            // 
            pMap.BackColor = System.Drawing.Color.AliceBlue;
            pMap.Controls.Add(btnCameraPictures);
            pMap.Controls.Add(pbMap);
            pMap.Dock = DockStyle.Fill;
            pMap.Location = new System.Drawing.Point(257, 24);
            pMap.Margin = new Padding(4, 3, 4, 3);
            pMap.Name = "pMap";
            pMap.Size = new System.Drawing.Size(929, 484);
            pMap.TabIndex = 11;
            // 
            // pMain
            // 
            pMain.Controls.Add(pMap);
            pMain.Controls.Add(splitter3);
            pMain.Controls.Add(pRightBottom);
            pMain.Controls.Add(splitter);
            pMain.Controls.Add(pLeft);
            pMain.Controls.Add(msMenu);
            pMain.Controls.Add(ssStatusStrip);
            pMain.Dock = DockStyle.Fill;
            pMain.Location = new System.Drawing.Point(0, 0);
            pMain.Margin = new Padding(4, 3, 4, 3);
            pMain.Name = "pMain";
            pMain.Size = new System.Drawing.Size(1186, 697);
            pMain.TabIndex = 1;
            // 
            // msMenu
            // 
            msMenu.Items.AddRange(new ToolStripItem[] { tsmiControlCenter, tsmiMain, tsmiUsers, tsmiOptions, tsmiTools, tsmiHelp, tsmiLogout, tsmiExit });
            msMenu.LayoutStyle = ToolStripLayoutStyle.Flow;
            msMenu.Location = new System.Drawing.Point(0, 0);
            msMenu.Name = "msMenu";
            msMenu.Padding = new Padding(7, 2, 0, 2);
            msMenu.Size = new System.Drawing.Size(1186, 24);
            msMenu.TabIndex = 4;
            msMenu.Text = "menuStrip1";
            // 
            // timer
            // 
            timer.Enabled = true;
            timer.Interval = 500;
            timer.Tick += Timer_Tick;
            // 
            // MainForm
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(1186, 697);
            Controls.Add(pMain);
            Icon = (System.Drawing.Icon)resources.GetObject("$this.Icon");
            Margin = new Padding(4, 3, 4, 3);
            Name = "MainForm";
            StartPosition = FormStartPosition.Manual;
            Text = "LiveView";
            FormClosing += MainForm_FormClosing;
            Shown += MainForm_Shown;
            ssStatusStrip.ResumeLayout(false);
            ssStatusStrip.PerformLayout();
            gbUserEvents.ResumeLayout(false);
            pLeft.ResumeLayout(false);
            pLeftBottom.ResumeLayout(false);
            gbPrimaryLogon.ResumeLayout(false);
            gbPrimaryLogon.PerformLayout();
            gbPortEvents.ResumeLayout(false);
            pRightBottom.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)pbMap).EndInit();
            pMap.ResumeLayout(false);
            pMain.ResumeLayout(false);
            pMain.PerformLayout();
            msMenu.ResumeLayout(false);
            msMenu.PerformLayout();
            ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.ToolStripMenuItem tsmiGeneralOptions;
        private System.Windows.Forms.ToolStripMenuItem tsmiOptions;
        private System.Windows.Forms.ToolStripMenuItem tsmiPersonalOptions;
        private System.Windows.Forms.ToolStripMenuItem tsmiDisplaySettings;
        private System.Windows.Forms.ToolStripMenuItem tsmiProfile;
        private System.Windows.Forms.ToolStripSeparator tssSeparator4;
        private System.Windows.Forms.ToolStripMenuItem tsmiUserAndGroupManagement;
        private System.Windows.Forms.ToolStripMenuItem tsmiUsers;
        private System.Windows.Forms.ToolStripMenuItem tsmiTemplates;
        private System.Windows.Forms.ToolStripSeparator tssSeparator3;
        private System.Windows.Forms.ToolStripMenuItem tsmiAutoCreateWizard;
        private System.Windows.Forms.ToolStripSeparator tssSeparator2;
        private System.Windows.Forms.ToolStripMenuItem tsmiSequentialChains;
        private System.Windows.Forms.ToolStripMenuItem tsmiGridManagement;
        private System.Windows.Forms.ToolStripSeparator tssSeparator;
        private System.Windows.Forms.ToolStripMenuItem tsmiServerAndCameraManagement;
        private System.Windows.Forms.Button btnLogin;
        private Mtf.Controls.PasswordBox tbPassword;
        private System.Windows.Forms.Label lblPassword;
        private System.Windows.Forms.TextBox tbUsername;
        private System.Windows.Forms.ToolStripMenuItem tsmiControlCenter;
        private System.Windows.Forms.ToolTip ttHint;
        private System.Windows.Forms.ImageList ilDatabaseIcons;
        private System.Windows.Forms.ToolStripButton tsbDatabaseUsage;
        private System.Windows.Forms.ToolStripStatusLabel tsslUptime;
        private System.Windows.Forms.ToolStripStatusLabel tsslSpaceHolder;
        private System.Windows.Forms.ToolStripStatusLabel tsslLoggedOnUser;
        private System.Windows.Forms.StatusStrip ssStatusStrip;
        private System.Windows.Forms.ToolStripMenuItem tsmiLogout;
        private System.Windows.Forms.ToolStripMenuItem tsmiExit;
        private System.Windows.Forms.ToolStripMenuItem tsmiLicense;
        private System.Windows.Forms.ToolStripMenuItem tsmiMain;
        private System.Windows.Forms.ToolStripMenuItem tsmiAbout;
        private System.Windows.Forms.ToolStripMenuItem tsmiMapCreator;
        private System.Windows.Forms.ToolStripMenuItem tsmiMotionPopup;
        private System.Windows.Forms.ToolStripMenuItem tsmiInputOutputPortSettings;
        private System.Windows.Forms.ToolStripMenuItem tsmiSynchronView;
        private System.Windows.Forms.ToolStripMenuItem tsmiBarCodeReadings;
        private System.Windows.Forms.ToolStripMenuItem tsmiPositioningMousePointer;
        private System.Windows.Forms.ToolStripMenuItem tsmiLogViewer;
        private System.Windows.Forms.ToolStripMenuItem tsmiLanguageEditor;
        private System.Windows.Forms.ToolStripMenuItem tsmiHelp;
        private System.Windows.Forms.ToolStripMenuItem tsmiTools;
        private System.Windows.Forms.Label lblUsername;
        private System.Windows.Forms.GroupBox gbUserEvents;
        private Mtf.Controls.MtfListView lvUserEvents;
        private System.Windows.Forms.ColumnHeader chEventName;
        private System.Windows.Forms.ColumnHeader chDescription;
        private System.Windows.Forms.Splitter splitter;
        private System.Windows.Forms.Panel pLeft;
        private System.Windows.Forms.Panel pLeftBottom;
        private System.Windows.Forms.Splitter splitter4;
        private Mtf.Controls.MtfTreeView tvInputOutputPorts;
        private System.Windows.Forms.ImageList ilInputOutputPortIcons;
        private System.Windows.Forms.Splitter splitter2;
        private Mtf.Controls.MtfListView lvInputOutputPorts;
        private System.Windows.Forms.ColumnHeader chPortName;
        private System.Windows.Forms.ColumnHeader chPortValue;
        private System.Windows.Forms.ColumnHeader chPortDirection;
        private System.Windows.Forms.GroupBox gbPrimaryLogon;
        private System.Windows.Forms.ColumnHeader chInputOutputPortEventNote;
        private System.Windows.Forms.ColumnHeader chInputOutputPortEventLoggedOnUser;
        private System.Windows.Forms.ColumnHeader chInputOutputPortEventPortState;
        private System.Windows.Forms.ColumnHeader chInputOutputPortEventPortNumber;
        private System.Windows.Forms.ColumnHeader chInputOutputPortEventDevice;
        private System.Windows.Forms.ColumnHeader chInputOutputPortEventDate;
        private System.Windows.Forms.ColumnHeader chInputOutputPortEventId;
        private Mtf.Controls.MtfListView lvPortEvents;
        private System.Windows.Forms.GroupBox gbPortEvents;
        private System.Windows.Forms.Splitter splitter3;
        private System.Windows.Forms.Panel pRightBottom;
        private Mtf.Controls.MtfPictureBox pbMap;
        private System.Windows.Forms.Button btnCameraPictures;
        private System.Windows.Forms.Panel pMap;
        private System.Windows.Forms.Panel pMain;
        private System.Windows.Forms.MenuStrip msMenu;
        private System.ComponentModel.BackgroundWorker bwCreateStatisticsMessage;
        private System.Windows.Forms.ToolStripStatusLabel tsslOsUptime;
        private Timer timer;
        private ToolStripStatusLabel tsslServerData;
        private ToolStripMenuItem tsmiKBD300ASimulator;
        private ToolStripStatusLabel tsslJoystick;
        private ToolStripMenuItem tsmiVncClient;
        private ToolStripMenuItem tsmiLicensePlates;
        private ToolStripMenuItem tsmiWantedPersons;
        private ToolStripMenuItem tsmiPicture3D;
        private ToolStripMenuItem tsmiFaceMatch;
        private ToolStripMenuItem tsmiPhoneCall;
    }
}