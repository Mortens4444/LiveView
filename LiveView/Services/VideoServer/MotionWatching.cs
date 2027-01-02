using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.Extensions;
using LiveView.Core.Services;
using LiveView.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.Permissions.Services;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace LiveView.Services.VideoServer
{
    /// <summary>Watches the motion of the motion triggered cameras and shows their popup, when the user who is logged in may view the camera.</summary>
    public static class MotionWatching
    {
        public static void Start(IServiceProvider serviceProvider, ILogger logger, Func<Camera, Camera, MotionPopup> createPopup, Action<Exception, string> onError)
        {
            var cameras = serviceProvider.GetRequiredService<ICameraRepository>().SelectMotionTriggeredCameras();
            var connectionTimeout = serviceProvider.GetRequiredService<IGeneralOptionsRepository>().Get(Setting.MaximumTimeToWaitForAVideoServerIs, 500);
            foreach (var motionCamera in cameras.Where(c => c.MotionTrigger != null))
            {
                var partnerCamera = motionCamera.PartnerCameraId.HasValue ? cameras.FirstOrDefault(c => c.Id == motionCamera.PartnerCameraId) : null;
                _ = WatchAsync(serviceProvider, logger, motionCamera, partnerCamera, connectionTimeout, createPopup, onError);
            }
        }

        private static async Task WatchAsync(IServiceProvider serviceProvider, ILogger logger, Camera motionCamera, Camera partnerCamera, int connectionTimeout,
            Func<Camera, Camera, MotionPopup> createPopup, Action<Exception, string> onError)
        {
            var description = $"Watching the motion of camera '{motionCamera}'";
            try
            {
                var server = serviceProvider.GetRequiredService<IVideoServerRepository>().Select(motionCamera.VideoServerId);
                var permissionManager = serviceProvider.GetRequiredService<PermissionManager<User>>();
                var motionPopup = createPopup(motionCamera, partnerCamera);
                var connected = await VideoCameraMotionTrigger.ConnectAsync(new AxMotionSignal(motionPopup.AxVideoMotion, motionCamera, server), motionCamera, () =>
                {
                    if (!motionPopup.Visible && CameraPermissionChecker.MayView(permissionManager.CurrentUser, motionCamera))
                    {
                        motionPopup.Show();
                    }
                }, ex => onError(ex, description), connectionTimeout);

                if (!connected)
                {
                    logger.LogWarning("{Description}: the video server is not connected yet.", description);
                }
            }
            catch (Exception ex)
            {
                logger.LogException(ex, description);
            }
        }
    }
}
