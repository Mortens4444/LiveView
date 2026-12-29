using LiveView.Agent.Maui.Services;
using System.Net.Sockets;

namespace LiveView.Agent.Maui
{
    /// <summary>
    /// The cameras of LiveView: the phone page of its web server (LiveView.WebApi). The user logs in there, and sees the cameras that they may view in LiveView too.
    /// </summary>
    public partial class CamerasPage : ContentPage
    {
        /// <summary>
        /// WebServer.Port of LiveView.
        /// </summary>
        private const int WebServerPort = 7125;

        /// <summary>
        /// The web view would wait for minutes for a computer whose firewall does not let the phone in.
        /// </summary>
        private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

        private readonly string serverHost;

#if ANDROID
        private FullScreenWebChromeClient? fullScreen;
#endif

        public CamerasPage(string serverHost)
        {
            this.serverHost = serverHost;
            InitializeComponent();
#if ANDROID
            webView.HandlerChanged += (sender, e) =>
            {
                if (webView.Handler is Microsoft.Maui.Handlers.WebViewHandler handler)
                {
                    handler.PlatformView.SetWebViewClient(new PinnedCertificateWebViewClient(handler, IsTrustedAsync));
                    fullScreen = new FullScreenWebChromeClient(handler.PlatformView);
                    handler.PlatformView.SetWebChromeClient(fullScreen);
                }
            };
#endif
            _ = OpenAsync();
        }

        /// <summary>
        /// First out of the full screen, then from the picture of a camera to the list, then out of the page.
        /// </summary>
        protected override bool OnBackButtonPressed()
        {
#if ANDROID
            if (fullScreen?.IsFullScreen == true)
            {
                fullScreen.Leave();
                return true;
            }

            if (webView.IsVisible && webView.Handler?.PlatformView is Android.Webkit.WebView view && view.CanGoBack())
            {
                view.GoBack();
                return true;
            }
#endif
            return base.OnBackButtonPressed();
        }

        private async Task OpenAsync()
        {
            errorPanel.IsVisible = false;
            webView.IsVisible = false;
            connectingIndicator.IsRunning = true;
            var isReachable = await IsWebServerReachableAsync();
            connectingIndicator.IsRunning = false;

            if (isReachable)
            {
                webView.IsVisible = true;
                webView.Source = new UrlWebViewSource { Url = $"https://{serverHost}:{WebServerPort}/mobile/?language=en" };
            }
            else
            {
                ShowUnreachable();
            }
        }

        private async Task<bool> IsWebServerReachableAsync()
        {
            try
            {
                using var client = new TcpClient();
                using var timeout = new CancellationTokenSource(ConnectTimeout);
                await client.ConnectAsync(serverHost, WebServerPort, timeout.Token);
                return true;
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException)
            {
                return false;
            }
        }

        private async void TryAgainButton_Clicked(object? sender, EventArgs e)
        {
            await OpenAsync();
        }

        private void WebView_Navigated(object? sender, WebNavigatedEventArgs e)
        {
            if (e.Result != WebNavigationResult.Success)
            {
                ShowUnreachable();
            }
        }

        private void ShowUnreachable()
        {
            ShowError($"The web server of LiveView cannot be reached ({serverHost}, port {WebServerPort}). Turn on \"Start web server when program starts\" in the General options of LiveView, and let the port in through the Windows firewall.");
        }

        private void ShowError(string text)
        {
            webView.IsVisible = false;
            errorLabel.Text = text;
            errorPanel.IsVisible = true;
        }

        /// <summary>
        /// LiveView makes its certificate itself, so nobody else can prove that it is the real one: the user accepts it once, and is asked again only when it changes.
        /// </summary>
        private async Task<bool> IsTrustedAsync(string fingerprint)
        {
            var accepted = AgentSettings.GetServerCertificate(serverHost);
            if (accepted == fingerprint)
            {
                return true;
            }

            var question = accepted.Length == 0
                ? "This is the first connection to the web server of this LiveView."
                : "The certificate of LiveView is not the one that was accepted earlier. It is normal after a new installation of Windows and about every two years. Otherwise somebody may be pretending to be LiveView.";
            if (!await DisplayAlertAsync(serverHost, $"{question} Do you trust it? Your LiveView password will be sent to it.\n\nSHA-256: {fingerprint}", "Trust", "Cancel"))
            {
                // The web view would only stay empty.
                ShowError("The certificate of the web server of LiveView was not accepted.");
                return false;
            }

            AgentSettings.SetServerCertificate(serverHost, fingerprint);
            return true;
        }
    }
}
