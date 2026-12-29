using LiveView.Agent.Maui.Interfaces;

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// Lets the app send its pictures while another app is on the screen or the phone is locked. Only Android can do it: with a foreground service,
    /// that is, with a notification that tells about it.
    /// </summary>
    public static class BackgroundSending
    {
#if ANDROID
        public static bool IsSupported => true;

        /// <summary>
        /// Between a successful <see cref="Start"/> and <see cref="Stop"/>.
        /// </summary>
        public static bool IsRunning => CameraService.IsRunning;

        /// <summary>
        /// Android lets the app use the camera in the background only when this is called while the app is on the screen.
        /// </summary>
        /// <param name="withMicrophone">During a call. It can be called again to change it.</param>
        public static void Start(bool withMicrophone = false)
        {
            CameraService.Start(withMicrophone);
        }

        public static void Stop()
        {
            CameraService.Stop();
        }

        /// <summary>
        /// The camera without a preview.
        /// </summary>
        public static IPhoneCameraDevice CreateCamera()
        {
            return new BackgroundCamera();
        }

        /// <summary>
        /// Without the permission it works too, but the notification is hidden.
        /// </summary>
        public static Task RequestNotificationAsync()
        {
            return Permissions.RequestAsync<Permissions.PostNotifications>();
        }
#else
        public static bool IsSupported => false;

        public static bool IsRunning => false;

        public static void Start(bool withMicrophone = false)
        {
        }

        public static void Stop()
        {
        }

        public static IPhoneCameraDevice CreateCamera()
        {
            throw new PlatformNotSupportedException();
        }

        public static Task RequestNotificationAsync()
        {
            return Task.CompletedTask;
        }
#endif
    }
}
