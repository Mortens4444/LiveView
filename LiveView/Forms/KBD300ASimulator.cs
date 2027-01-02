using LiveView.Core.Services.Pipe;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.HardwareKey.Enums;
using Mtf.LanguageService;
using Mtf.LanguageService.Windows.Forms;
using Mtf.Permissions.Enums;
using System;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class KBD300ASimulator : BaseView, IKBD300ASimulatorView
    {
        private KBD300ASimulatorPresenter presenter;

        public KBD300ASimulator(IServiceProvider serviceProvider) : base(serviceProvider, typeof(KBD300ASimulatorPresenter))
        {
            InitializeComponent();
            colorize = false;

            permissionManager.ApplyPermissionsOnControls(this);

            Translator.Translate(this);

            // The same limit as in MainPresenter.SendMessageToFullScreenCamera.
            kbd300aSimulator.Enabled = Globals.HardwareKey.LiveViewEdition != LiveViewEdition.Basic;

            // The menu asks for the pan, tilt and zoom permissions only.
            EnableButton("Btn_Preset", CameraManagementPermissions.Preset);
            EnableButton("Btn_Pattern", CameraManagementPermissions.Pattern);

            var title = Text;
            kbd300aSimulator.CameraSelected += (sender, cameraId) => kbd300aSimulator.PipeName = KBD300ASimulatorServer.GetCameraPipeName(Database.Constants.PipeServerName, cameraId);
            kbd300aSimulator.ServerAvailableChanged += (sender, e) => Text = kbd300aSimulator.ServerAvailable ? title : $"{title} - {Lng.Elem("No full screen camera window answers")}";
        }

        /// <summary>Without a user nobody may move the cameras, and nobody has the permission to close the window.</summary>
        public void CloseAfterLogout()
        {
            canBeClosedAlways = true;
            Close();
        }

        private void EnableButton(string name, CameraManagementPermissions permission)
        {
            foreach (var button in kbd300aSimulator.Controls.Find(name, true))
            {
                button.Enabled = permissionManager.HasPermission(permission) == AccessResult.Allowed;
            }
        }
    }
}
