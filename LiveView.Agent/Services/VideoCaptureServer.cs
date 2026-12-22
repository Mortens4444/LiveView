using Database.Services;
using LiveView.Core.Extensions;
using LiveView.Core.Services;
using LiveView.Core.Services.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.Controls.Video.OpenCvSharp;
using Mtf.Extensions;
using Mtf.MessageBoxes;
using Mtf.Network;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Threading;

namespace LiveView.Agent.Services
{
    public class VideoCaptureServer : IDisposable
    {
        public CancellationTokenSource CancellationTokenSource
        {
            get => cancellationTokenSource;
        }

        private CancellationTokenSource cancellationTokenSource;
        private int bufferSize;
        private ILogger<VideoCaptureServer> logger;
        private List<ImageCaptureServer> imageCaptureServers = new List<ImageCaptureServer>();
        private bool disposed;

        public VideoCaptureServer(IServiceProvider serviceProvider)
        {
            logger = serviceProvider.GetRequiredService<ILogger<VideoCaptureServer>>();
            bufferSize = AppConfig.GetInt32(Database.Constants.ImageCaptureServerBufferSize, 409600);
            cancellationTokenSource = new CancellationTokenSource();
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (disposed)
            {
                return;
            }

            if (disposing)
            {
                foreach (var imageCaptureServer in imageCaptureServers)
                {
                    imageCaptureServer.Dispose();
                }

                cancellationTokenSource?.CancelAndDispose();
            }

            disposed = true;
        }

        public void StartAll(LiveViewConnector liveViewConnector)
        {
            Console.WriteLine("Starting video capture servers...");
            var json = AppConfig.GetString(Database.Constants.StartCameras);
            var videoCaptureIds = Json.Deserialize<List<string>>(json);

            if (!TryGetPassword(out var password))
            {
                return;
            }

            foreach (var videoCaptureId in videoCaptureIds)
            {
                Start(videoCaptureId, liveViewConnector, password);
            }
        }

        /// <summary>
        /// The camera stream password: from the configuration if it is set there, otherwise from the database of LiveView
        /// (see <see cref="CameraStreamPassword"/>). Read once: restart the agent after it is changed. Without it the cameras
        /// are not shared: a stream without a password could be watched by anybody on the network.
        /// </summary>
        private bool TryGetPassword(out string password)
        {
            password = AppConfig.GetString(Database.Constants.LiveViewAgentCameraStreamPassword).Trim();
            if (password.Length > 0)
            {
                return true;
            }

            try
            {
                password = CameraStreamPassword.Get();
                return true;
            }
            catch (Exception ex)
            {
                var message = $"The cameras are not shared: the camera stream password cannot be read from the database ({ex.Message}). " +
                    $"Set {Database.Constants.LiveViewAgentCameraStreamPassword} in the configuration of the agent to the password shown in LiveView, " +
                    "General options, Camera streams tab, and restart the agent.";
                Console.Error.WriteLine(message);
                logger.LogError(ex, message);
                return false;
            }
        }

        private void Start(string videoCaptureId, LiveViewConnector liveViewConnector, string password)
        {
            try
            {
                Console.WriteLine($"Starting video capture server ({videoCaptureId})");
                var videoCapture = Int32.TryParse(videoCaptureId, out var videoCaptureIndex) ?
                    new VideoCapture(videoCaptureIndex) : new VideoCapture(videoCaptureId);

                // Cameras should have unique values
                //var exposure = generalOptionsRepository.Get<int>(Database.Enums.Setting.Exposure, 0);
                //videoCapture.Set(VideoCaptureProperties.Exposure, exposure); // -4, 1, 0.75

                //var brightness = generalOptionsRepository.Get<int>(Database.Enums.Setting.Brightness, 0);
                //videoCapture.Set(VideoCaptureProperties.Brightness, brightness); // 50 (scale 0–100)

                //var gain = generalOptionsRepository.Get<int>(Database.Enums.Setting.Gain, 0);
                //videoCapture.Set(VideoCaptureProperties.Gain, gain); // 10

                var imageCaptureServer = new ImageCaptureServer(new VideoCaptureImageSource(videoCapture), videoCaptureId)
                {
                    BufferSize = bufferSize,
                    Password = password
                };
                imageCaptureServers.Add(imageCaptureServer);
                imageCaptureServer.FPS = AppConfig.GeByte(Database.Constants.LiveViewAgentImageCaptureServerFps, 4);

                var videoCaptureServer = imageCaptureServer.StartVideoCaptureServer(cancellationTokenSource);
                //var videoCaptureServer = new VideoCaptureServer();
                //var server = videoCaptureServer.StartVideoCaptureServer(liveViewConnector, videoCapture, videoCaptureId);
                Console.WriteLine($"Video capture server ({videoCaptureId}): {videoCaptureServer}");
                liveViewConnector.AddVideoCaptureWithServer(videoCaptureId, videoCapture, videoCaptureServer);
                Console.Title = $"LiveView Agent: {videoCaptureServer}";
            }
            catch (Exception ex)
            {
                logger.LogException(ex, $"Start video capture server {videoCaptureId} failed.");
                ErrorBox.Show(ex);
            }
        }
    }
}
