using Database.Interfaces;
using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using Microsoft.Extensions.Logging;
using Mtf.Controls.Video.ActiveX;
using System;

namespace LiveView.Presenters
{
    public class MotionPopupPresenter : BasePresenter
    {
        private readonly IVideoServerRepository videoServerRepository;
        private readonly ILogger<MotionPopup> logger;
        private IMotionPopupView view;

        public MotionPopupPresenter(MotionPopupPresenterDependencies dependencies)
            : base(dependencies)
        {
            videoServerRepository = dependencies.VideoServerRepository;
            logger = dependencies.Logger;
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IMotionPopupView;
        }

        public override void Load()
        {
            Start(view.AxVideoPlayerWindow, view.Camera);
            if (view.PartnerCamera != null)
            {
                Start(view.AxVideoPlayerWindow2, view.PartnerCamera);
            }
            else
            {
                view.PRight.Visible = false;
            }
        }

        public void Stop()
        {
            view.AxVideoPlayerWindow.AxVideoPlayer.Stop();
            if (view.PartnerCamera != null)
            {
                view.AxVideoPlayerWindow2.AxVideoPlayer.Stop();
            }
        }

        private void Start(AxVideoPlayerWindow window, Camera camera)
        {
            try
            {
                var server = videoServerRepository.Select(camera.VideoServerId);
                window.AxVideoPlayer.Start(server.IpAddress, camera.Guid, server.Username, VideoServerPasswordCryptor.PasswordDecrypt(server.EncryptedPassword));
            }
            catch (Exception ex)
            {
                // The other camera can still be shown.
                logger.LogException(ex, $"Camera '{camera}' cannot be shown in the motion popup.");
            }
        }
    }
}
