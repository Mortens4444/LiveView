using AxVIDEOCONTROL4Lib;
using Database.Models;
using LiveView.Core.Services;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.Controls.Video.ActiveX;
using Mtf.LanguageService;
using System;
using System.ComponentModel;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class MotionPopup : BaseView, IMotionPopupView
    {
        private const int WS_EX_TOPMOST = 0x00000008;

        private readonly Camera partnerCamera;

        public AxVideoPlayerWindow AxVideoPlayerWindow => axVideoPlayerWindow;

        public AxVideoPlayerWindow AxVideoPlayerWindow2 => axVideoPlayerWindow2;

        public AxVideoMotion AxVideoMotion => axVideoMotion;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Camera Camera { get; private set; }

        /// <summary>Null when there is none, or the user must not view it.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Camera PartnerCamera { get; private set; }

        public MotionPopup(IServiceProvider serviceProvider, Camera camera, Camera partnerCamera = null) : base(serviceProvider, typeof(MotionPopupPresenter))
        {
            InitializeComponent();
            Camera = camera;
            this.partnerCamera = partnerCamera;
            Text = $"{Lng.Elem("Motion")}: {camera?.CameraName}";

            // It covers the other windows: whoever sees it must be able to close it, also without the permission to close windows.
            canBeClosedAlways = true;
        }

        /// <summary>It opens by itself: it must not take the keyboard from the window the user works with.</summary>
        protected override bool ShowWithoutActivation => true;

        /// <summary>Not the TopMost property: that would activate the window when it is shown.</summary>
        protected override CreateParams CreateParams
        {
            get
            {
                var createParams = base.CreateParams;
                createParams.ExStyle |= WS_EX_TOPMOST;
                return createParams;
            }
        }

        /// <summary>The cameras are played only while the window is shown: at every motion the same window is shown again.</summary>
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                WinAPI.BringToFrontWithoutActivation(Handle);
                ShowPartnerCamera();
                SetPresenter();
                Presenter?.Load();
            }
            else if (!Disposing && !IsDisposed)
            {
                (Presenter as MotionPopupPresenter)?.Stop();
            }
        }

        /// <summary>Without a partner the camera fills the window.</summary>
        private void ShowPartnerCamera()
        {
            PartnerCamera = CameraPermissionChecker.MayView(permissionManager?.CurrentUser, partnerCamera) ? partnerCamera : null;
            pRight.Visible = PartnerCamera != null;
            splitter.Visible = PartnerCamera != null;
            pLeft.Dock = PartnerCamera != null ? DockStyle.Left : DockStyle.Fill;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                // The motion detection belongs to the window, it has to stay alive for the next motion.
                e.Cancel = true;
                Hide();
            }
            base.OnFormClosing(e);
        }
    }
}
