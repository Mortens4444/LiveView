#if ANDROID
using Android.Content.PM;
using Android.Views;
using Android.Webkit;

namespace LiveView.Agent.Maui.Services
{
    /// <summary>
    /// Shows the full screen picture of a web page. MAUI puts it behind the modal pages, where it cannot be seen.
    /// </summary>
    internal sealed class FullScreenWebChromeClient : WebChromeClient
    {
        private readonly Android.Views.View webView;
        private Android.Views.View? picture;
        private ICustomViewCallback? callback;

        public FullScreenWebChromeClient(Android.Views.View webView)
        {
            this.webView = webView;
        }

        public bool IsFullScreen => picture != null;

        /// <summary>
        /// Tells the page to leave the full screen; it calls <see cref="OnHideCustomView"/>.
        /// </summary>
        public void Leave()
        {
            callback?.OnCustomViewHidden();
        }

        public override void OnShowCustomView(Android.Views.View? view, ICustomViewCallback? callback)
        {
            if (picture != null || view == null || webView.RootView is not ViewGroup window)
            {
                callback?.OnCustomViewHidden();
                return;
            }

            picture = view;
            this.callback = callback;
            window.AddView(view, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            ShowSystemBars(false);
            // The picture turns with the phone, even when the rotation of the phone is locked.
            SetOrientation(ScreenOrientation.Sensor);
        }

        public override void OnHideCustomView()
        {
            if (picture == null)
            {
                return;
            }

            (picture.Parent as ViewGroup)?.RemoveView(picture);
            picture = null;
            callback = null;
            ShowSystemBars(true);
            SetOrientation(ScreenOrientation.Unspecified);
        }

        private void ShowSystemBars(bool show)
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(30) || webView.RootView?.WindowInsetsController is not IWindowInsetsController controller)
            {
                return;
            }

            if (show)
            {
                controller.Show(WindowInsets.Type.SystemBars());
            }
            else
            {
                controller.SystemBarsBehavior = (int)WindowInsetsControllerBehavior.ShowTransientBarsBySwipe;
                controller.Hide(WindowInsets.Type.SystemBars());
            }
        }

        private static void SetOrientation(ScreenOrientation orientation)
        {
            if (Platform.CurrentActivity is Android.App.Activity activity)
            {
                activity.RequestedOrientation = orientation;
            }
        }
    }
}
#endif
