using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Net.Wifi;
using Android.OS;

namespace LiveView.Agent.Maui;

/// <summary>
/// Keeps the app and the network running while the phone is locked or another app is on the screen, and tells it in a notification. It ends when the
/// app is closed.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeCamera | ForegroundService.TypeMicrophone)]
public class CameraService : Service
{
    private const int NotificationId = 1;
    private const string ChannelId = "camera";
    private const string MicrophoneExtra = "microphone";

    private PowerManager.WakeLock? wakeLock;
    private WifiManager.WifiLock? wifiLock;

    public static bool IsRunning { get; private set; }

    /// <param name="withMicrophone">During a call. It can be called again to change it.</param>
    public static void Start(bool withMicrophone)
    {
        // The app is on the screen now, or the service runs already, so an ordinary start is enough.
        var context = Android.App.Application.Context;
        context.StartService(new Intent(context, typeof(CameraService)).PutExtra(MicrophoneExtra, withMicrophone));
    }

    public static void Stop()
    {
        var context = Android.App.Application.Context;
        context.StopService(new Intent(context, typeof(CameraService)));
    }

    public override IBinder? OnBind(Intent? intent)
    {
        return null;
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            ShowNotification(intent?.GetBooleanExtra(MicrophoneExtra, false) == true);
            Lock();
            IsRunning = true;
        }
        catch (Exception ex)
        {
            // Android refused it. The app sends only while it is on the screen.
            Console.Error.WriteLine($"The camera service cannot be started: {ex}");
            StopSelf();
        }

        // After the system has stopped the app, the service alone could not do anything.
        return StartCommandResult.NotSticky;
    }

    /// <summary>
    /// The user closed the app in the list of the open apps.
    /// </summary>
    public override void OnTaskRemoved(Intent? rootIntent)
    {
        base.OnTaskRemoved(rootIntent);
        StopSelf();
    }

    public override void OnDestroy()
    {
        IsRunning = false;
        Unlock();
        base.OnDestroy();
    }

    private void ShowNotification(bool withMicrophone)
    {
        var title = withMicrophone ? "Call with LiveView" : "LiveView can see the camera of this phone";
        var open = PendingIntent.GetActivity(this, 0, PackageManager!.GetLaunchIntentForPackage(PackageName!)!, PendingIntentFlags.Immutable);
        Notification.Builder builder;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            var manager = (NotificationManager)GetSystemService(NotificationService)!;
            manager.CreateNotificationChannel(new NotificationChannel(ChannelId, "Sending in the background", NotificationImportance.Low));
            builder = new Notification.Builder(this, ChannelId);
        }
        else
        {
#pragma warning disable CA1422, CS0618
            builder = new Notification.Builder(this);
#pragma warning restore CA1422, CS0618
        }

        var notification = builder
            .SetSmallIcon(Android.Resource.Drawable.IcMenuCamera)!
            .SetContentTitle(title)!
            .SetContentText("Tap to open the app and stop it.")!
            .SetContentIntent(open)!
            .SetOngoing(true)!
            .Build()!;
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            StartForeground(NotificationId, notification, withMicrophone ? ForegroundService.TypeCamera | ForegroundService.TypeMicrophone : ForegroundService.TypeCamera);
        }
        else
        {
            StartForeground(NotificationId, notification);
        }
    }

    /// <summary>
    /// Otherwise the processor sleeps while the screen is off, and LiveView loses the phone.
    /// </summary>
    private void Lock()
    {
        if (wakeLock != null)
        {
            return;
        }

        wakeLock = ((PowerManager)GetSystemService(PowerService)!).NewWakeLock(WakeLockFlags.Partial, "LiveViewAgent:Camera");
        wakeLock?.Acquire();

        // Newer phones ignore this one while the screen is off, it does no harm there.
#pragma warning disable CA1422, CS0618
        wifiLock = ((WifiManager)GetSystemService(WifiService)!).CreateWifiLock(Android.Net.WifiMode.FullHighPerf, "LiveViewAgent:Camera");
#pragma warning restore CA1422, CS0618
        wifiLock?.Acquire();
    }

    private void Unlock()
    {
        wakeLock?.Release();
        wakeLock = null;
        wifiLock?.Release();
        wifiLock = null;
    }
}
