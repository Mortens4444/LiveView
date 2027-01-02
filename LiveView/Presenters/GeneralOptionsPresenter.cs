using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.Services.Net;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Services;
using LiveView.Recording;
using Microsoft.Extensions.Logging;
using Mtf.Database;
using Mtf.Extensions;
using Mtf.Joystick;
using Mtf.LanguageService;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using System;
using System.Configuration;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;

namespace LiveView.Presenters
{
    public class GeneralOptionsPresenter : BasePresenter
    {
        private IGeneralOptionsView view;
        private readonly ILogger<GeneralOptionsForm> logger;
        private readonly ITemplateRepository templateRepository;
        private readonly IUserRepository userRepository;
        private readonly IGroupRepository groupRepository;
        private readonly IGroupMembersRepository groupMembersRepository;
        private readonly ICameraRepository cameraRepository;
        private readonly PermissionManager<User> permissionManager;
        public const string AutoDetect = "Auto detect";

        public GeneralOptionsPresenter(GeneralOptionsPresenterDependencies dependencies)
            : base(dependencies)
        {
            templateRepository = dependencies.TemplateRepository;
            userRepository = dependencies.UserRepository;
            groupRepository = dependencies.GroupRepository;
            groupMembersRepository = dependencies.GroupMembersRepository;
            cameraRepository = dependencies.CameraRepository;
            permissionManager = dependencies.PermissionManager;
            logger = dependencies.Logger;
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IGeneralOptionsView;
        }

        public void CalibrateJoystick()
        {
            var calibrated = JoystickHandler.CalibrateJoystick();
            var state = JoystickHandler.State;
            view.LblJoystickCoordinates.Text = calibrated && state != null
                ? $"{Lng.Elem("Joystick coordinates")}: X = {state.X}, Y = {state.Y}"
                : Lng.Elem("Joystick not found.");
        }

        public override void Load()
        {
            var groups = groupRepository.SelectAll();
            var users = userRepository.SelectAll();
            var usersInGroups = groupMembersRepository.SelectAll();
            var templates = templateRepository.SelectAll();

            var userInGroupIds = usersInGroups
                .Where(ug => ug.UserId == permissionManager.CurrentUser.Tag.Id)
                .Select(ug => ug.GroupId)
                .ToList();

            var userGroups = groups
                .Where(g => userInGroupIds.Contains(g.Id))
                .ToList();

            userGroups.AddRange(groups.Where(g => g.ParentGroupId.HasValue && userInGroupIds.Contains(g.ParentGroupId.Value)));

            var filteredUsers = users
                .Where(u => usersInGroups.Any(ug => ug.UserId == u.Id && userGroups.Any(g => g.Id == ug.GroupId)))
                .OrderBy(u => u.Username)
                .ToList();

            view.CbUsers.AddItems(filteredUsers);
            view.CbUsers.Items.Insert(0, String.Empty);
            view.CbAutoLoadedTemplate.AddItems(templates);
            view.CbAutoLoadedTemplate.Items.Insert(0, String.Empty); // No template is loaded.
            
            var templateToLoadAutomatically = generalOptionsRepository.Get(Setting.AutoLoadedTemplate, String.Empty);
            if (!String.IsNullOrEmpty(templateToLoadAutomatically))
            {
                for (int i = 0; i < view.CbAutoLoadedTemplate.Items.Count; i++)
                {
                    if (view.CbAutoLoadedTemplate.Items[i] is Template template && template.TemplateName == templateToLoadAutomatically)
                    {
                        view.CbAutoLoadedTemplate.SelectedIndex = i;
                        break;
                    }
                }
            }

            LoadCameraOpenedAfterLogin();

            var userToLogInAutomatically = generalOptionsRepository.Get(Setting.AutoLoginUser, String.Empty);
            if (!String.IsNullOrEmpty(userToLogInAutomatically))
            {
                for (int i = 0; i < view.CbUsers.Items.Count; i++)
                {
                    if (view.CbUsers.Items[i] is User user && user.Username == userToLogInAutomatically)
                    {
                        view.CbUsers.SelectedIndex = i;
                        break;
                    }
                }
            }

            view.NudFPS.Value = generalOptionsRepository.Get(Setting.FPS, 25);
            view.NudRestartTemplate.Value = generalOptionsRepository.Get(Setting.RestartTemplate, 0);
            view.NudMaximumTimeToWaitForNewPicture.Value = generalOptionsRepository.Get(Setting.MaximumTimeToWaitForNewPicture, 300);
            view.NudMaximumDeflectionBetweenLiveViewAndRecorder.Value = generalOptionsRepository.Get(Setting.MaximumDeflectionBetweenLiveViewAndRecorder, 1000);
            view.NudStatisticMessageAfterEveryMinutes.Value = generalOptionsRepository.Get(Setting.StatisticMessageAfterEveryMinutes, 1440);
            view.NudTimeBetweenCheckVideoServers.Value = generalOptionsRepository.Get(Setting.TimeBetweenCheckVideoServers, 3000);
            view.NudMaximumTimeToWaitForAVideoServerIs.Value = generalOptionsRepository.Get(Setting.MaximumTimeToWaitForAVideoServerIs, 500);
            view.NudWantedPersonMatchCount.Value = generalOptionsRepository.Get(Setting.WantedPersonMatchCount, FaceMatchForm.DefaultMatchCount);

            view.ChkReduceSequenceUsageOfNetworkAndCPU.Checked = generalOptionsRepository.Get(Setting.ReduceSequenceUsageOfNetworkAndCPU, false);
            view.ChkDeblock.Checked = generalOptionsRepository.Get(Setting.Deblock, false);
            view.ChkCloseSequenceApplicationOnFullScreenDisplayDevice.Checked = generalOptionsRepository.Get(Setting.CloseSequenceApplicationOnFullScreenDisplayDevice, false);
            view.ChkLiveView.Checked = generalOptionsRepository.Get(Setting.LiveView, false);
            view.ChkThreading.Checked = generalOptionsRepository.Get(Setting.Threading, true);
            view.ChkOpenMotionPopupWhenProgramStarts.Checked = generalOptionsRepository.Get(Setting.OpenMotionPopupWhenProgramStarts, false);
            view.ChkOpenControlCenterWhenProgramStarts.Checked = generalOptionsRepository.Get(Setting.OpenControlCenterWhenProgramStarts, true);
            view.ChkStartWebServerWhenProgramStarts.Checked = generalOptionsRepository.Get(Setting.StartWebServerWhenProgramStarts, false);
            view.ChkStartAgentWhenProgramStarts.Checked = generalOptionsRepository.Get(Setting.StartAgentWhenProgramStarts, false);
            view.ChkShareMicrophone.Checked = generalOptionsRepository.Get(Setting.ShareMicrophoneOfThisComputer, false);
            view.ChkCompressPictures.Checked = generalOptionsRepository.Get(Setting.CompressPicturesOfThisComputer, false);
            view.ChkHomeKeySetsMousePosition.Checked = generalOptionsRepository.Get(Setting.HomeKeySetsMousePosition, false);
            view.ChkUseCustomNoSignalImage.Checked = generalOptionsRepository.Get(Setting.UseCustomNoSignalImage, false);
            view.ChkVerboseDebugLogging.Checked = generalOptionsRepository.Get(Setting.VerboseDebugLogging, false);

            var portNames = SerialPort.GetPortNames();
            view.CbKBD300ACOMPort.AddItems(portNames);
            view.CbKBD300ACOMPort.Items.Insert(0, String.Empty);
            view.CbWatchdogPort.AddItems(portNames);
            view.CbWatchdogPort.Items.Insert(0, String.Empty);
            view.CbWatchdogPort.Items.Insert(1, Lng.Elem(AutoDetect));

            SelectPort(view.CbKBD300ACOMPort, generalOptionsRepository.Get(Setting.KBD300ACOMPort, String.Empty));
            var watchdogPort = generalOptionsRepository.Get(Setting.WatchdogPort, String.Empty);
            if (watchdogPort == AutoDetect)
            {
                view.CbWatchdogPort.SelectedIndex = 1;
            }
            else
            {
                SelectPort(view.CbWatchdogPort, watchdogPort);
            }
            view.TbRecorderUrl.Text = generalOptionsRepository.Get(Setting.RecorderUrl, String.Empty);
            view.TbCameraStreamPassword.Text = CameraStreamPassword.Get();
            var inMemoryStorage = Database.Services.DatabaseInitializer.IsInMemoryStorage;
            var databaseRepository = new Mtf.Database.BaseRepository(Database.Services.DatabaseInitializer.ConnectionString);
            var usage = inMemoryStorage ? -1 : databaseRepository.GetDatabaseUsagePercentageWithLimit();
            view.TbDatabaseUsage.Text = usage == -1 ? "N/A" : $"{usage}%";
            var connection = ConnectionStringParts.Parse(ConfigurationManager.ConnectionStrings["LiveViewConnectionString"]?.ConnectionString);
            view.TbDataSource.Text = connection.DataSource;
            view.TbDatabaseName.Text = connection.DatabaseName;
            var policeConnection = ConnectionStringParts.Parse(PoliceLists.ConnectionString);
            view.TbPoliceDataSource.Text = policeConnection.DataSource;
            view.TbPoliceDatabaseName.Text = policeConnection.DatabaseName;
            view.NudConnectionTimeout.Value = Mtf.Database.BaseRepository.CommandTimeout > 0
                ? Convert.ToDecimal(Mtf.Database.BaseRepository.CommandTimeout)
                : Convert.ToDecimal(30);

            view.ChkIntegratedSecurity.Checked = connection.IntegratedSecurity;
            if (connection.IntegratedSecurity)
            {
                view.TbUsername.Text = inMemoryStorage ? Environment.UserName : databaseRepository.ExecuteQuery("SELECT SYSTEM_USER").Rows[0][0].ToString();
                view.LblPassword.Visible = false;
                view.TbPassword.Visible = false;
            }
            else
            {
                view.TbUsername.Text = connection.Username;
                view.TbPassword.Text = connection.Password;
            }

            view.ChkEncrypt.Checked = connection.Encrypt;
            view.ChkPooling.Checked = connection.Pooling;
        }

        public void LoadDefaultSettings()
        {
            view.NudFPS.Value = 25;
            view.NudRestartTemplate.Value = 0;
            view.NudMaximumTimeToWaitForNewPicture.Value = 300;
            view.NudMaximumDeflectionBetweenLiveViewAndRecorder.Value = 5000;
            view.NudStatisticMessageAfterEveryMinutes.Value = 1440;
            view.NudTimeBetweenCheckVideoServers.Value = 3000;
            view.NudMaximumTimeToWaitForAVideoServerIs.Value = 5000;
            view.NudWantedPersonMatchCount.Value = FaceMatchForm.DefaultMatchCount;

            view.ChkReduceSequenceUsageOfNetworkAndCPU.Checked = false;
            view.ChkDeblock.Checked = false;
            view.ChkCloseSequenceApplicationOnFullScreenDisplayDevice.Checked = false;
            view.ChkLiveView.Checked = false;
            view.ChkThreading.Checked = true;
            view.ChkOpenMotionPopupWhenProgramStarts.Checked = true;
            view.ChkOpenControlCenterWhenProgramStarts.Checked = false;
            view.ChkStartWebServerWhenProgramStarts.Checked = false;
            view.ChkStartAgentWhenProgramStarts.Checked = false;
            view.ChkShareMicrophone.Checked = false;
            view.ChkCompressPictures.Checked = false;
            view.ChkHomeKeySetsMousePosition.Checked = false;
            view.ChkUseCustomNoSignalImage.Checked = false;
            view.ChkVerboseDebugLogging.Checked = false;

            if (view.CbUsers.Items.Count > 0)
            {
                view.CbUsers.SelectedIndex = 0;
            }

            view.RbVerboseLogEveryEvents.Checked = false;
            view.RbVerboseLogOnlyErrors.Checked = true;
        }

        public void LoadStandardSettings()
        {
            view.NudFPS.Value = 25;
            view.NudRestartTemplate.Value = 0;
            view.NudMaximumTimeToWaitForNewPicture.Value = 300;
            view.NudMaximumDeflectionBetweenLiveViewAndRecorder.Value = 1000;
            view.NudStatisticMessageAfterEveryMinutes.Value = 1440;
            view.NudTimeBetweenCheckVideoServers.Value = 3000;
            view.NudMaximumTimeToWaitForAVideoServerIs.Value = 500;
            view.NudWantedPersonMatchCount.Value = FaceMatchForm.DefaultMatchCount;

            view.ChkReduceSequenceUsageOfNetworkAndCPU.Checked = false;
            view.ChkDeblock.Checked = false;
            view.ChkCloseSequenceApplicationOnFullScreenDisplayDevice.Checked = false;
            view.ChkLiveView.Checked = false;
            view.ChkThreading.Checked = true;
            view.ChkOpenMotionPopupWhenProgramStarts.Checked = false;
            view.ChkOpenControlCenterWhenProgramStarts.Checked = false;
            view.ChkStartWebServerWhenProgramStarts.Checked = false;
            view.ChkStartAgentWhenProgramStarts.Checked = false;
            view.ChkShareMicrophone.Checked = false;
            view.ChkCompressPictures.Checked = false;
            view.ChkHomeKeySetsMousePosition.Checked = false;
            view.ChkUseCustomNoSignalImage.Checked = false;
            view.ChkVerboseDebugLogging.Checked = false;

            if (view.CbUsers.Items.Count > 0)
            {
                view.CbUsers.SelectedIndex = 0;
            }

            view.RbVerboseLogEveryEvents.Checked = false;
            view.RbVerboseLogOnlyErrors.Checked = true;
        }

        public void SelectNoSignalImage()
        {
            if (view.FolderBrowserDialog.ShowDialog() == DialogResult.OK)
            {
                view.PbNoSignalImage.Image = Image.FromFile(view.FolderBrowserDialog.SelectedPath);
            }
        }

        /// <summary>The first item (empty) means that no camera is opened after login.</summary>
        private void LoadCameraOpenedAfterLogin()
        {
            var cameras = cameraRepository.SelectAll().OrderBy(camera => camera.CameraName).ToList();
            view.CbCameraOpenedAfterLogin.AddItems(cameras);
            view.CbCameraOpenedAfterLogin.Items.Insert(0, String.Empty);
            var cameraId = generalOptionsRepository.Get(Setting.CameraOpenedAfterLogin, 0);
            var selected = cameras.FirstOrDefault(camera => camera.Id == cameraId);
            view.CbCameraOpenedAfterLogin.SelectedItem = selected != null ? selected : (object)String.Empty;
        }

        /// <summary>The saved port is added to the list when it is not available now (e.g. the device is not connected), otherwise saving the options would clear it.</summary>
        private static void SelectPort(ComboBox comboBox, string portName)
        {
            if (!String.IsNullOrEmpty(portName) && !comboBox.Items.Contains(portName))
            {
                comboBox.Items.Add(portName);
            }

            comboBox.SelectedItem = portName ?? String.Empty;
        }

        public void SaveSettings()
        {
            var recorderUrl = view.TbRecorderUrl.Text.Trim();
            if (recorderUrl.Length > 0 && !RecorderEndpoint.TryParseConnectionUrl(recorderUrl, out _))
            {
                ShowError("The recorder connection URL is not valid. Copy the ConnectionUrl line of the registration.json of the recorder service: https://liveview:key@address:port/?sha256=hash");
                return;
            }

            var cameraStreamPassword = view.TbCameraStreamPassword.Text.Trim();
            if (cameraStreamPassword.Length < CameraStreamPassword.MinLength)
            {
                ShowError($"The password of the camera streams must be at least {CameraStreamPassword.MinLength} characters long.");
                return;
            }

            generalOptionsRepository.Set(Setting.RecorderUrl, recorderUrl);
            if (cameraStreamPassword != CameraStreamPassword.Get())
            {
                CameraStreamPassword.Set(cameraStreamPassword);
            }
            generalOptionsRepository.Set(Setting.AutoLoadedTemplate, view.CbAutoLoadedTemplate.SelectedItem is Template template ? template.TemplateName : String.Empty);
            generalOptionsRepository.Set(Setting.CameraOpenedAfterLogin, view.CbCameraOpenedAfterLogin.SelectedItem is Camera cameraOpenedAfterLogin ? cameraOpenedAfterLogin.Id : 0);
            var username = view.CbUsers.SelectedItem is User user ? user.Username : String.Empty;
            generalOptionsRepository.Set(Setting.AutoLoginUser, username);

            generalOptionsRepository.Set(Setting.ReduceSequenceUsageOfNetworkAndCPU, view.ChkReduceSequenceUsageOfNetworkAndCPU.Checked);
            generalOptionsRepository.Set(Setting.Deblock, view.ChkDeblock.Checked);
            generalOptionsRepository.Set(Setting.CloseSequenceApplicationOnFullScreenDisplayDevice, view.ChkCloseSequenceApplicationOnFullScreenDisplayDevice.Checked);
            generalOptionsRepository.Set(Setting.LiveView, view.ChkLiveView.Checked);
            generalOptionsRepository.Set(Setting.Threading, view.ChkThreading.Checked);
            generalOptionsRepository.Set(Setting.OpenMotionPopupWhenProgramStarts, view.ChkOpenMotionPopupWhenProgramStarts.Checked);
            generalOptionsRepository.Set(Setting.OpenControlCenterWhenProgramStarts, view.ChkOpenControlCenterWhenProgramStarts.Checked);
            generalOptionsRepository.Set(Setting.StartWebServerWhenProgramStarts, view.ChkStartWebServerWhenProgramStarts.Checked);
            generalOptionsRepository.Set(Setting.StartAgentWhenProgramStarts, view.ChkStartAgentWhenProgramStarts.Checked);
            var isAgentChanged = generalOptionsRepository.Get(Setting.ShareMicrophoneOfThisComputer, false) != view.ChkShareMicrophone.Checked
                || generalOptionsRepository.Get(Setting.CompressPicturesOfThisComputer, false) != view.ChkCompressPictures.Checked;
            generalOptionsRepository.Set(Setting.ShareMicrophoneOfThisComputer, view.ChkShareMicrophone.Checked);
            generalOptionsRepository.Set(Setting.CompressPicturesOfThisComputer, view.ChkCompressPictures.Checked);
            generalOptionsRepository.Set(Setting.HomeKeySetsMousePosition, view.ChkHomeKeySetsMousePosition.Checked);
            generalOptionsRepository.Set(Setting.UseCustomNoSignalImage, view.ChkUseCustomNoSignalImage.Checked);
            generalOptionsRepository.Set(Setting.VerboseDebugLogging, view.ChkVerboseDebugLogging.Checked);

            generalOptionsRepository.Set(Setting.FPS, (int)view.NudFPS.Value);
            generalOptionsRepository.Set(Setting.RestartTemplate, (int)view.NudRestartTemplate.Value);
            generalOptionsRepository.Set(Setting.MaximumTimeToWaitForNewPicture, (int)view.NudMaximumTimeToWaitForNewPicture.Value);
            generalOptionsRepository.Set(Setting.MaximumDeflectionBetweenLiveViewAndRecorder, (int)view.NudMaximumDeflectionBetweenLiveViewAndRecorder.Value);
            generalOptionsRepository.Set(Setting.StatisticMessageAfterEveryMinutes, (int)view.NudStatisticMessageAfterEveryMinutes.Value);
            generalOptionsRepository.Set(Setting.TimeBetweenCheckVideoServers, (int)view.NudTimeBetweenCheckVideoServers.Value);
            generalOptionsRepository.Set(Setting.MaximumTimeToWaitForAVideoServerIs, (int)view.NudMaximumTimeToWaitForAVideoServerIs.Value);
            generalOptionsRepository.Set(Setting.WantedPersonMatchCount, (int)view.NudWantedPersonMatchCount.Value);

            generalOptionsRepository.Set(Setting.KBD300ACOMPort, view.CbKBD300ACOMPort.SelectedItem);
            generalOptionsRepository.Set(Setting.WatchdogPort, view.CbWatchdogPort.SelectedIndex == 1 ? AutoDetect : view.CbWatchdogPort.SelectedItem);

            logger.LogInfo(SettingsManagementPermissions.UpdateStatic, "Settings has been changed.");
            Globals.OnGeneralOptionsChanged();
            if (isAgentChanged)
            {
                LocalAgentStarter.RestartWithNewSettings(generalOptionsRepository, logger);
            }
        }

        public void GenerateConfigFile()
        {
            if (view.SaveFileDialog.ShowDialog() == DialogResult.OK)
            {
                var loginDetails = view.ChkIntegratedSecurity.Checked ? "Integrated Security=True" :
                    $"User ID={view.TbUsername.Text};Password={view.TbPassword.Text}";

                var configuration = new XElement("configuration",
                    new XElement("connectionStrings",
                        new XElement("add",
                            new XAttribute("name", "MasterConnectionString"),
                            new XAttribute("connectionString", $"Data Source={view.TbDataSource.Text};Initial Catalog=master;{loginDetails};"),
                            new XAttribute("providerName", "Microsoft.Data.SqlClient")
                        ),
                        new XElement("add",
                            new XAttribute("name", "LiveViewConnectionString"),
                            new XAttribute("connectionString", $"Data Source={view.TbDataSource.Text};Initial Catalog={view.TbDatabaseName.Text};{loginDetails};Encrypt={view.ChkEncrypt.Checked};Pooling={view.ChkPooling.Checked}"),
                            new XAttribute("providerName", "Microsoft.Data.SqlClient")
                        ),
                        String.IsNullOrWhiteSpace(view.TbPoliceDataSource.Text) || String.IsNullOrWhiteSpace(view.TbPoliceDatabaseName.Text) ? null : new XElement("add",
                            new XAttribute("name", PoliceLists.ConnectionStringName),
                            new XAttribute("connectionString", $"Data Source={view.TbPoliceDataSource.Text};Initial Catalog={view.TbPoliceDatabaseName.Text};{loginDetails};Encrypt={view.ChkEncrypt.Checked};Pooling={view.ChkPooling.Checked}"),
                            new XAttribute("providerName", "Microsoft.Data.SqlClient")
                        )
                    )
                );

                configuration.Save(view.SaveFileDialog.FileName);

                var path = Path.GetDirectoryName(view.SaveFileDialog.FileName);
                var webConfigFilePath = Path.Combine(Application.StartupPath, "web.config");
                var appConfigPath = Path.Combine(Application.StartupPath, "App.config");
                var aspnetRegiisPath = @"C:\Windows\Microsoft.NET\Framework\v4.0.30319\aspnet_regiis.exe";

                // Step 1: Copy connection strings to web.config
                //if (File.Exists(view.SaveFileDialog.FileName))
                //{
                //    var webConfigContent = File.ReadAllText(view.SaveFileDialog.FileName);
                //    File.WriteAllText(webConfigFilePath, webConfigContent);
                //    Console.WriteLine("web.config updated with connection strings.");
                //}
                //else
                //{
                //    Console.WriteLine("ConnectionStrings.xml file not found.");
                //    return;
                //}

                // Step 2: Encrypt connection strings in web.config
                if (File.Exists(aspnetRegiisPath))
                {
                    var encryptionCmd = $"\"{aspnetRegiisPath}\" -pef \"connectionStrings\" \"{path}\" -prov DataProtectionConfigurationProvider";
                    var process = Process.Start("cmd.exe", $"/c {encryptionCmd}");
                    process.WaitForExit();
                    ShowInfo("Connection strings in web.config have been encrypted.");
                }
                else
                {
                    ShowError("aspnet_regiis.exe not found.");
                    return;
                }

                // Step 3: Update App.config with encrypted connection strings
                //if (File.Exists(webConfigFilePath) && File.Exists(appConfigPath))
                //{
                //    var webConfig = new XmlDocument();
                //    webConfig.Load(webConfigFilePath);

                //    var encryptedConnectionStrings = webConfig.SelectSingleNode("//connectionStrings");
                //    if (encryptedConnectionStrings != null)
                //    {
                //        var appConfig = new XmlDocument();
                //        appConfig.Load(appConfigPath);

                //        var configurationNode = appConfig.SelectSingleNode("/configuration");
                //        if (configurationNode == null)
                //        {
                //            ShowError("Error: Unable to locate the configuration node in App.config.");
                //            return;
                //        }

                //        // Remove old connectionStrings section
                //        var oldConnectionStrings = configurationNode.SelectSingleNode("connectionStrings");
                //        if (oldConnectionStrings != null)
                //        {
                //            configurationNode.RemoveChild(oldConnectionStrings);
                //        }

                //        // Add encrypted connectionStrings section
                //        var importedConnectionStrings = appConfig.ImportNode(encryptedConnectionStrings, true);
                //        if (importedConnectionStrings.Attributes != null)
                //        {
                //            var configProtectionProviderAttr = appConfig.CreateAttribute("configProtectionProvider");
                //            configProtectionProviderAttr.Value = "DataProtectionConfigurationProvider";
                //            importedConnectionStrings.Attributes.Append(configProtectionProviderAttr);
                //        }
                //        configurationNode.AppendChild(importedConnectionStrings);

                //        // Save updated App.config
                //        appConfig.Save(appConfigPath);
                //        ShowInfo("App.config updated with encrypted connection strings.");
                //    }
                //    else
                //    {
                //        ShowError("No connectionStrings section found in web.config.");
                //    }
                //}
                //else
                //{
                //    ShowError("Required files not found (web.config or App.config).");
                //}
            }
        }

        public void ChangeIntegratedSecurity()
        {
            if (view.ChkIntegratedSecurity.Checked)
            {
                view.LblPassword.Visible = false;
                view.TbPassword.Visible = false;
            }
            else
            {
                view.LblPassword.Visible = true;
                view.TbPassword.Visible = true;
            }
        }
    }
}
