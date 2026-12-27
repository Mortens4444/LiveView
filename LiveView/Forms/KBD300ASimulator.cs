using LiveView.Core.Services.Pipe;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.HardwareKey.Enums;
using Mtf.LanguageService;
using Mtf.LanguageService.Windows.Forms;
using System;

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

            var title = Text;
            kbd300aSimulator.CameraSelected += (sender, cameraId) => kbd300aSimulator.PipeName = KBD300ASimulatorServer.GetCameraPipeName(Database.Constants.PipeServerName, cameraId);
            kbd300aSimulator.ServerAvailableChanged += (sender, e) => Text = kbd300aSimulator.ServerAvailable ? title : $"{title} - {Lng.Elem("No full screen camera window answers")}";
        }
    }
}
