using Android.App;
using Android.Content;
using Android.Media;

namespace LiveView.Agent.Maui;

/// <summary>
/// Rings with the ring tone of the phone, as its sound settings (silent, vibrate) allow it.
/// </summary>
public static class CallRinger
{
    private const int NotificationId = 2;
    private const string ChannelId = "call";

    private static Ringtone? ringtone;

    public static void Start(bool showNotification)
    {
        Stop();
        var context = Android.App.Application.Context;
        ringtone = RingtoneManager.GetRingtone(context, RingtoneManager.GetActualDefaultRingtoneUri(context, RingtoneType.Ringtone));
        if (ringtone != null)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(28))
            {
                ringtone.Looping = true;
            }

            ringtone.Play();
        }

        if (showNotification && OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            ShowNotification(context);
        }
    }

    public static void Stop()
    {
        ringtone?.Stop();
        ringtone = null;
        (Android.App.Application.Context.GetSystemService(Context.NotificationService) as NotificationManager)?.Cancel(NotificationId);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android26.0")]
    private static void ShowNotification(Context context)
    {
        var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        var channel = new NotificationChannel(ChannelId, "Calls of LiveView", NotificationImportance.High);
        channel.SetSound(null, null); // The ring tone is played anyway.
        manager.CreateNotificationChannel(channel);
        var open = PendingIntent.GetActivity(context, 0, context.PackageManager!.GetLaunchIntentForPackage(context.PackageName!)!, PendingIntentFlags.Immutable);
        manager.Notify(NotificationId, new Notification.Builder(context, ChannelId)
            .SetSmallIcon(Android.Resource.Drawable.SymCallIncoming)!
            .SetContentTitle("LiveView is calling")!
            .SetContentText("Tap to open the app and answer it.")!
            .SetCategory(Notification.CategoryCall)!
            .SetVisibility(NotificationVisibility.Public)!
            .SetContentIntent(open)!
            .SetAutoCancel(true)!
            .Build()!);
    }
}
