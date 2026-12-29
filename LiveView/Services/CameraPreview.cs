using CameraForms.Services;
using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services;
using Database.Services.PasswordHashers;
using LiveView.Core.Services;
using LiveView.Core.Services.MotionRecording;
using LiveView.Core.Services.Net;
using LiveView.Dto;
using LiveView.Extensions;
using Microsoft.Extensions.Logging;
using Mtf.Controls;
using Mtf.Controls.Video;
using Mtf.Controls.Video.ActiveX;
using Mtf.Controls.Video.FFmpeg;
using Mtf.Extensions;
using Mtf.LanguageService;
using Mtf.Network.EventArg;
using Mtf.Permissions.Services;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace LiveView.Services
{
    /// <summary>
    /// Shows the live picture of one camera (or of a video source of an agent) on a panel, below the other controls of the panel.
    /// It has a player for the modes that LiveView can show itself. When there is no picture, the reason is shown in its place.
    /// </summary>
    public sealed class CameraPreview
    {
        private readonly Control parent;
        private readonly PermissionManager<User> permissionManager;
        private readonly ICameraRepository cameraRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly IReadOnlyCollection<Database.Models.VideoServer> videoServers;
        private readonly ILogger logger;

        /// <summary>
        /// Kept until the panel is disposed: while it tries to connect to a video server that does not answer, disposing it takes more than 10 seconds.
        /// </summary>
        private Control videoServerWindow; // an AxVideoPlayerWindow, see HideVideoServerWindow

        /// <summary>What is on the panel now, null when nothing is shown.</summary>
        private Control player;
        private MyVideoCaptureClient videoCaptureClient;
        private object shown;

        public CameraPreview(Control parent, PermissionManager<User> permissionManager, ICameraRepository cameraRepository, IVideoSourceRepository videoSourceRepository,
            IReadOnlyCollection<Database.Models.VideoServer> videoServers, ILogger logger)
        {
            this.parent = parent;
            this.permissionManager = permissionManager;
            this.cameraRepository = cameraRepository;
            this.videoSourceRepository = videoSourceRepository;
            this.videoServers = videoServers;
            this.logger = logger;
        }

        /// <param name="source">A <see cref="Camera"/> or a <see cref="VideoSourceDto"/>. When it is shown already, it is only moved.</param>
        public void Show(object source, Rectangle bounds)
        {
            if (player != null && !(player is Label) && Equals(source, shown))
            {
                player.Bounds = bounds;
                return;
            }

            Stop();
            shown = source;
            try
            {
                if (source is Camera camera)
                {
                    ShowCamera(camera, bounds);
                }
                else if (source is VideoSourceDto videoSource)
                {
                    var stored = VideoSourceFinder.Find(videoSource, videoSourceRepository);
                    ShowVideoSource(stored?.Item1.ServerIp ?? videoSource.Agent.ServerIp, videoSource.Name, videoSource.Agent.ServerIp, videoSource.Agent.AgentPort, bounds);
                }
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                logger.LogError(ex, "The preview of {Source} could not be started.", source);
                Stop();
                ShowMessage(ex.Message, bounds);
            }
        }

        public void Stop()
        {
            shown = null;
            if (videoCaptureClient != null)
            {
                videoCaptureClient.FrameArrived -= VideoCaptureClient_FrameArrived;
                videoCaptureClient.Stop();
                videoCaptureClient = null;
            }

            if (player != null && player == videoServerWindow)
            {
                HideVideoServerWindow();
            }
            else if (player != null)
            {
                // The other players stop when they are disposed.
                parent.Controls.Remove(player);
                player.Dispose();
            }

            player = null;
        }

        private void ShowCamera(Camera camera, Rectangle bounds)
        {
            if (camera.FullscreenMode == CameraMode.VideoSource)
            {
                var videoSourceInfo = camera.VideoSourceId.HasValue ? videoSourceRepository.SelectVideoSourceInfo(camera.VideoSourceId) : camera.StreamUrl?.GetVideoSourceInfo();
                var stored = videoSourceInfo == null ? null : videoSourceRepository.SelectVideoSourceAndAgentInfoByName(videoSourceInfo.Item1, videoSourceInfo.Item2);
                if (stored?.Item1 == null || stored.Item2 == null)
                {
                    ShowMessage("The video source of the camera is not found.", bounds);
                    return;
                }

                ShowVideoSource(stored.Item1.ServerIp, stored.Item2.Name, stored.Item1.ServerIp, stored.Item2.Port, bounds);
                return;
            }

            if (!CameraPermissionChecker.MayView(permissionManager?.CurrentUser, camera))
            {
                ShowNoPermission(bounds);
                return;
            }

            switch (camera.FullscreenMode)
            {
                case CameraMode.AxVideoPlayer:
                    ShowCameraOfVideoServer(camera, bounds);
                    break;
                case CameraMode.SunellCamera:
                case CameraMode.SunellLegacyCamera:
                    ShowMessage("A camera of this mode has no picture here, but it can be saved in the grid.", bounds);
                    break;
                default:
                    ShowStream(camera, bounds);
                    break;
            }
        }

        // Mtf.Controls.Video.ActiveX is a 32-bit assembly: only the methods that touch it may name its types, and they are never inlined.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void HideVideoServerWindow()
        {
            ((AxVideoPlayerWindow)videoServerWindow).AxVideoPlayer.Stop();
            videoServerWindow.Visible = false;
        }

        private void ShowCameraOfVideoServer(Camera camera, Rectangle bounds)
        {
            if (Environment.Is64BitProcess)
            {
                ShowMessage("A camera of this mode has no picture here, but it can be saved in the grid.", bounds);
                return;
            }

            StartVideoServerWindow(camera, bounds);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void StartVideoServerWindow(Camera camera, Rectangle bounds)
        {
            var server = videoServers.FirstOrDefault(videoServer => videoServer.Id == camera.VideoServerId);
            if (server == null)
            {
                ShowMessage("The video server of the camera is not found.", bounds);
                return;
            }

            videoServerWindow ??= Add(new AxVideoPlayerWindow { BackgroundImageLayout = ImageLayout.Stretch }, bounds);
            player = videoServerWindow;
            videoServerWindow.Bounds = bounds;
            videoServerWindow.Visible = true;
            ((AxVideoPlayerWindow)videoServerWindow).AxVideoPlayer.Start(server.IpAddress, camera.Guid, server.Username, VideoServerPasswordCryptor.PasswordDecrypt(server.EncryptedPassword));
        }

        /// <summary>From the recorder when it serves the camera, as in the camera windows: many cameras cannot send their stream twice.</summary>
        private void ShowStream(Camera camera, Rectangle bounds)
        {
            var url = CameraUrl.Resolve(camera.StreamUrl, camera);
            if (String.IsNullOrWhiteSpace(url))
            {
                ShowMessage("The camera has no stream URL.", bounds);
                return;
            }

            var recorderSource = RecorderLocator.Default.GetStreamSource(camera);
            if (recorderSource != null)
            {
                Add(new MortoGraphyWindow
                {
                    Username = recorderSource.Username,
                    Password = recorderSource.Password,
                    ServerCertificateHash = recorderSource.CertificateHash
                }, bounds).Start(recorderSource.Url);
            }
            else if (camera.FullscreenMode == CameraMode.MortoGraphy)
            {
                Add(new MortoGraphyWindow(), bounds).Start(url);
            }
            else
            {
                Add(new FFmpegWindow { ReconnectDelay = CameraReconnection.Delay }, bounds).Start(url);
            }
        }

        /// <param name="storedServerIp">The address of the agent in the database: the cameras that show the video source refer to it.</param>
        private void ShowVideoSource(string storedServerIp, string name, string serverIp, int port, Rectangle bounds)
        {
            var cameras = VideoSourceCameras.Select(cameraRepository, videoSourceRepository, storedServerIp, name);
            if (!VideoSourceCameras.MayView(permissionManager, cameras, null))
            {
                ShowNoPermission(bounds);
                return;
            }

            Add(new MtfPictureBox { SizeMode = PictureBoxSizeMode.StretchImage }, bounds);
            videoCaptureClient = new MyVideoCaptureClient(serverIp, port, CameraStreamPassword.Get());
            videoCaptureClient.FrameArrived += VideoCaptureClient_FrameArrived;
            videoCaptureClient.Start();
        }

        private void VideoCaptureClient_FrameArrived(object sender, FrameArrivedEventArgs e)
        {
            var pictureBox = ReferenceEquals(sender, videoCaptureClient) ? player : null;
            if (pictureBox == null)
            {
                e.Frame?.Dispose();
                return;
            }

            try
            {
                // The decoded frame is not used elsewhere: shown without a copy, SetImage disposes the previous one.
                pictureBox.SetImage(e.Frame, false);
            }
            catch (InvalidOperationException)
            {
                // The preview has been stopped meanwhile.
            }
        }

        private void ShowNoPermission(Rectangle bounds)
        {
            ShowMessage("No permission to view this camera.", bounds);
        }

        private void ShowMessage(string message, Rectangle bounds)
        {
            Add(new Label { Text = Lng.Elem(message), BackColor = Color.Black, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter }, bounds);
        }

        /// <summary>The added control is the last one of the panel, so it is below the others: it must not cover e.g. the settings of the grid.</summary>
        private TControl Add<TControl>(TControl control, Rectangle bounds) where TControl : Control
        {
            control.Bounds = bounds;
            player = control;
            parent.Controls.Add(control);
            return control;
        }
    }
}
