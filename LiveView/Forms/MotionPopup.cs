using AxVIDEOCONTROL4Lib;
using Database.Models;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.Controls.Video.ActiveX;
using System;
using System.ComponentModel;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class MotionPopup : BaseView, IMotionPopupView
    {
        public AxVideoPlayerWindow AxVideoPlayerWindow => axVideoPlayerWindow;

        public AxVideoPlayerWindow AxVideoPlayerWindow2 => axVideoPlayerWindow2;

        public AxVideoMotion AxVideoMotion => axVideoMotion;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Camera Camera { get; private set; }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Camera PartnerCamera { get; private set; }

        public Panel PRight => pRight;

        public MotionPopup(IServiceProvider serviceProvider, Camera camera, Camera partnerCamera = null) : base(serviceProvider, typeof(MotionPopupPresenter))
        {
            InitializeComponent();
            Camera = camera;
            PartnerCamera = partnerCamera;
        }

        /// <summary>The cameras are played only while the window is shown: at every motion the same window is shown again.</summary>
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                SetPresenter();
                Presenter?.Load();
            }
            else if (!Disposing && !IsDisposed)
            {
                (Presenter as MotionPopupPresenter)?.Stop();
            }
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
