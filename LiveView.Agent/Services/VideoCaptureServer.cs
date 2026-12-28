using Database.Services;
using LiveView.Core.Extensions;
using LiveView.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.Controls.Video.OpenCvSharp;
using Mtf.Extensions;
using Mtf.Network;
using Mtf.Network.Interfaces;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Linq;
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
        private readonly List<VideoFileImageSource> videoFiles = new List<VideoFileImageSource>();
        private bool disposed;

        /// <summary>The images of the video files are encoded as WebP, which is slow: a full HD image takes half a second.</summary>
        private const int MaxVideoFileWidth = 800;
        private const int MaxVideoFileFps = 10;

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
                videoFiles.ForEach(videoFile => videoFile.Dispose());
            }

            disposed = true;
        }

        /// <param name="password">
        /// The camera stream password (<see cref="AgentCameraStreamPassword"/>). Null: the cameras are not shared, because a
        /// stream without a password could be watched by anybody on the network.
        /// </param>
        public void StartAll(LiveViewConnector liveViewConnector, string password)
        {
            if (password == null)
            {
                return;
            }

            Console.WriteLine("Starting video capture servers...");
            foreach (var videoCaptureId in GetVideoCaptureIds())
            {
                Start(videoCaptureId, liveViewConnector, password);
            }
        }

        /// <summary>The video files of the StartCameras setting. The others are the numbers of the webcams and the URLs of streams.</summary>
        public static List<string> GetVideoFiles()
        {
            return GetVideoCaptureIds().Where(IsVideoFile).ToList();
        }

        private static List<string> GetVideoCaptureIds()
        {
            return Json.Deserialize<List<string>>(AppConfig.GetString(Database.Constants.StartCameras));
        }

        private static bool IsVideoFile(string videoCaptureId)
        {
            return !Int32.TryParse(videoCaptureId, out _) && !videoCaptureId.Contains("://", StringComparison.Ordinal);
        }

        private void Start(string videoCaptureId, LiveViewConnector liveViewConnector, string password)
        {
            try
            {
                Console.WriteLine($"Starting video capture server ({videoCaptureId})");
                var isVideoFile = IsVideoFile(videoCaptureId);

                // The one of a video file is empty: it is only for the pan, tilt and zoom commands, which do nothing to a file.
                var videoCapture = isVideoFile ? new VideoCapture() :
                    Int32.TryParse(videoCaptureId, out var videoCaptureIndex) ? new VideoCapture(videoCaptureIndex) : new VideoCapture(videoCaptureId);

                // Cameras should have unique values
                //var exposure = generalOptionsRepository.Get<int>(Database.Enums.Setting.Exposure, 0);
                //videoCapture.Set(VideoCaptureProperties.Exposure, exposure); // -4, 1, 0.75

                //var brightness = generalOptionsRepository.Get<int>(Database.Enums.Setting.Brightness, 0);
                //videoCapture.Set(VideoCaptureProperties.Brightness, brightness); // 50 (scale 0–100)

                //var gain = generalOptionsRepository.Get<int>(Database.Enums.Setting.Gain, 0);
                //videoCapture.Set(VideoCaptureProperties.Gain, gain); // 10

                var videoFile = isVideoFile ? new VideoFileImageSource(videoCaptureId) { MaxWidth = MaxVideoFileWidth } : null;
                var imageCaptureServer = new ImageCaptureServer(videoFile ?? (IImageSource)new VideoCaptureImageSource(videoCapture), videoCaptureId)
                {
                    BufferSize = bufferSize,
                    Password = password
                };
                imageCaptureServers.Add(imageCaptureServer);
                imageCaptureServer.FPS = AppConfig.GeByte(Database.Constants.LiveViewAgentImageCaptureServerFps, 4);
                if (isVideoFile)
                {
                    videoFiles.Add(videoFile);
                    videoFile.IsWatched = () => imageCaptureServer.Server?.ConnectedClients.IsEmpty == false;
                    imageCaptureServer.FPS = Math.Min(imageCaptureServer.FPS, MaxVideoFileFps);
                }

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
                ExceptionBox.Show(ex);
            }
        }
    }
}
