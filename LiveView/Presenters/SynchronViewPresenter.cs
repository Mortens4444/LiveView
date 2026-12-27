using AxVIDEOCONTROL4Lib;
using Database.Interfaces;
using Database.Models;
using Database.Services.PasswordHashers;
using LiveView.Core.Services;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Mtf.Controls.Video.ActiveX;
using Mtf.Permissions.Services;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class SynchronViewPresenter : BasePresenter
    {
        private ISynchronViewView view;
        private readonly IVideoServerRepository videoServerRepository;
        private readonly ICameraRepository cameraRepository;
        private readonly ILogger<SynchronView> logger;
        private readonly PermissionManager<User> permissionManager;
        private readonly ReadOnlyCollection<VideoServer> videoServers;

        public SynchronViewPresenter(SynchronViewPresenterDependencies dependencies)
            : base(dependencies)
        {
            videoServerRepository = dependencies.VideoServerRepository;
            cameraRepository = dependencies.CameraRepository;
            logger = dependencies.Logger;
            permissionManager = dependencies.PermissionManager;
            videoServers = videoServerRepository.SelectAll();
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as ISynchronViewView;
        }

        public void Goto()
        {
            GotoDate(view.AxVideoPicture1);
            GotoDate(view.AxVideoPicture2);
            GotoDate(view.AxVideoPicture3);
            GotoDate(view.AxVideoPicture4);
        }

        public void Pause()
        {
            Stop(view.AxVideoPicture1);
            Stop(view.AxVideoPicture2);
            Stop(view.AxVideoPicture3);
            Stop(view.AxVideoPicture4);
        }

        public void Play()
        {
            Play(view.AxVideoPicture1);
            Play(view.AxVideoPicture2);
            Play(view.AxVideoPicture3);
            Play(view.AxVideoPicture4);
        }

        public void StepBack()
        {
            Prev(view.AxVideoPicture1);
            Prev(view.AxVideoPicture2);
            Prev(view.AxVideoPicture3);
            Prev(view.AxVideoPicture4);
        }

        public void StepNext()
        {
            Next(view.AxVideoPicture1);
            Next(view.AxVideoPicture2);
            Next(view.AxVideoPicture3);
            Next(view.AxVideoPicture4);
        }

        public override void Load()
        {
            var cameras = cameraRepository.SelectAll().Where(camera => CameraPermissionChecker.MayView(permissionManager.CurrentUser, camera)).ToList();
            CameraListProvider.PopulateMenuItems(
                view.TsmiChangeCameraTo,
                videoServers,
                videoServer => videoServer.ToString(),
                videoServer => cameras.Where(c => c.VideoServerId == videoServer.Id),
                camera => camera.ToString(),
                CameraMenuItem_Click
            );
        }

        private void CameraMenuItem_Click(object sender, EventArgs e)
        {
            if (sender is ToolStripMenuItem menuItem && menuItem.Tag is Camera camera)
            {
                var dropDownMenu = menuItem.GetCurrentParent() as ToolStripDropDownMenu;
                var contextMenu = dropDownMenu?.OwnerItem?.OwnerItem?.Owner as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is AxVideoPlayerWindow axVideoPlayerWindow)
                {
                    var videoPicture = axVideoPlayerWindow.AxVideoPicture;
                    if (videoPicture.IsConnected())
                    {
                        videoPicture.Disconnect();
                    }
                    var server = videoServers.FirstOrDefault(s => s.Id == camera.VideoServerId);
                    if (server != null)
                    {
                        videoPicture.Connect(server.IpAddress, camera.Guid, server.Username, VideoServerPasswordCryptor.PasswordDecrypt(server.EncryptedPassword));
                    }
                }
            }
        }

        public void SetSpeed()
        {
            SetSpeed(view.AxVideoPicture1, (short)view.TbSpeed.Value);
            SetSpeed(view.AxVideoPicture2, (short)view.TbSpeed.Value);
            SetSpeed(view.AxVideoPicture3, (short)view.TbSpeed.Value);
            SetSpeed(view.AxVideoPicture4, (short)view.TbSpeed.Value);
        }

        public void ChangeOsdState()
        {
            SetOsd(view.AxVideoPicture1, view.ChkOsd.Checked);
            SetOsd(view.AxVideoPicture2, view.ChkOsd.Checked);
            SetOsd(view.AxVideoPicture3, view.ChkOsd.Checked);
            SetOsd(view.AxVideoPicture4, view.ChkOsd.Checked);
        }

        private void SetOsd(AxVideoPicture videoPicture, bool enable)
        {
            if (videoPicture.IsConnected())
            {
                videoPicture.OSD = enable;
                videoPicture.ShowDateTime = enable;
            }
        }

        private void Play(AxVideoPicture videoPicture)
        {
            if (videoPicture.IsConnected())
            {
                videoPicture.Play();
            }
        }

        private void Stop(AxVideoPicture videoPicture)
        {
            if (videoPicture.IsConnected())
            {
                videoPicture.Stop();
            }
        }

        private void GotoDate(AxVideoPicture videoPicture)
        {
            if (videoPicture.IsConnected())
            {
                videoPicture.Time = view.DtpImageDate.Value.Date
                    .AddHours((int)view.NudHour.Value)
                    .AddMinutes((int)view.NudMinute.Value)
                    .AddSeconds((int)view.NudSecond.Value);
            }
        }

        private void Prev(AxVideoPicture videoPicture)
        {
            if (videoPicture.IsConnected())
            {
                videoPicture.Prev();
            }
        }

        private void Next(AxVideoPicture videoPicture)
        {
            if (videoPicture.IsConnected())
            {
                videoPicture.Next();
            }
        }

        private void SetSpeed(AxVideoPicture videoPicture, short speed)
        {
            if (videoPicture.IsConnected())
            {
                videoPicture.Speed = speed;
            }
        }
    }
}
