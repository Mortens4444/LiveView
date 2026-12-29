using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Mtf.LanguageService;
using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Controls
{
    /// <summary>
    /// Shows a page of the program with WebView2. The page (Resources\Map3D) and everything it asks for come from this process, on a host name that does not exist:
    /// nothing is read from the network or from the disk.
    /// </summary>
    [ToolboxItem(false)]
    public abstract class LocalPageView : UserControl
    {
        /// <summary>The top level domain "invalid" is reserved: it can never be the name of a real server.</summary>
        private const string BaseUrl = "https://map3d.liveview.invalid/";
        private const string ResourcePrefix = "Map3D/";

        protected static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private readonly string startPage;
        private readonly Label message = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Visible = false };
        private WebView2 webView;

        /// <param name="startPage">The file name of the page.</param>
        protected LocalPageView(string startPage)
        {
            this.startPage = startPage;
            Controls.Add(message);
        }

        /// <summary>The page can get messages: it has sent the message "ready".</summary>
        protected bool IsPageReady { get; set; }

        /// <summary>There is something to show, so the browser is started again when it has stopped.</summary>
        protected abstract bool HasContent { get; }

        /// <summary>The folder of the browser data (cache). The program folder is read-only for the users.</summary>
        private static string UserDataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sziltech", "LiveView", "WebView2");

        /// <summary>A message of the page. The first one has the type "ready", it comes again after the page was loaded again: then it needs everything.</summary>
        protected abstract void OnMessage(string json);

        /// <summary>The page cannot be shown.</summary>
        protected virtual void OnFailed(string reason)
        {
        }

        /// <summary>What is not a file of the page.</summary>
        /// <returns>Null when it is a file.</returns>
        protected abstract CoreWebView2WebResourceResponse GetResponse(CoreWebView2Environment environment, string path, string query);

        protected static CoreWebView2WebResourceResponse CreateNotFound(CoreWebView2Environment environment)
        {
            return environment.CreateWebResourceResponse(null, 404, "Not Found", String.Empty);
        }

        protected static CoreWebView2WebResourceResponse CreateResponse(CoreWebView2Environment environment, byte[] content, string contentType)
        {
            return environment.CreateWebResourceResponse(new MemoryStream(content, false), 200, "OK", $"Content-Type: {contentType}\r\nCache-Control: no-store");
        }

        /// <summary>Nothing happens when it was started already.</summary>
        protected void StartBrowser()
        {
            if (webView == null)
            {
                _ = StartBrowserAsync();
            }
        }

        private async Task StartBrowserAsync()
        {
            webView = new WebView2 { Dock = DockStyle.Fill, AllowExternalDrop = false, DefaultBackgroundColor = Color.LightSteelBlue };
            Controls.Add(webView);
            try
            {
                var environment = await CoreWebView2Environment.CreateAsync(null, UserDataFolder);
                await webView.EnsureCoreWebView2Async(environment);
                if (IsDisposed)
                {
                    return;
                }

                SetUp(webView.CoreWebView2);
                webView.CoreWebView2.Navigate(BaseUrl + startPage);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                ShowMessage("The 3D view needs the Microsoft Edge WebView2 Runtime, it is not installed on this computer.");
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                // The window may have been closed while the browser was starting.
                if (!IsDisposed)
                {
                    ShowMessage("The 3D model could not be shown.", ex.Message);
                }
            }
        }

        private void SetUp(CoreWebView2 browser)
        {
            var settings = browser.Settings;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreDefaultScriptDialogsEnabled = false;
            settings.AreDevToolsEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.IsBuiltInErrorPageEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            settings.IsPinchZoomEnabled = false;
            settings.IsReputationCheckingRequired = false;
            settings.IsStatusBarEnabled = false;
            settings.IsSwipeNavigationEnabled = false;
            settings.IsZoomControlEnabled = false;

            browser.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            browser.WebResourceRequested += Browser_WebResourceRequested;
            browser.WebMessageReceived += Browser_WebMessageReceived;
            browser.NavigationStarting += (sender, e) => e.Cancel = !e.Uri.StartsWith(BaseUrl, StringComparison.Ordinal);
            browser.NewWindowRequested += (sender, e) => e.Handled = true;
            browser.PermissionRequested += (sender, e) => e.State = CoreWebView2PermissionState.Deny;
            browser.ProcessFailed += Browser_ProcessFailed;
        }

        private void Browser_ProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
        {
            switch (e.ProcessFailedKind)
            {
                case CoreWebView2ProcessFailedKind.RenderProcessExited:
                    // The page asks for everything again when it is ready.
                    IsPageReady = false;
                    BeginInvoke(new Action(() => webView?.CoreWebView2?.Reload()));
                    break;
                case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                    // The browser cannot be used any more: a new one is started.
                    IsPageReady = false;
                    BeginInvoke(new Action(() =>
                    {
                        Controls.Remove(webView);
                        webView.Dispose();
                        webView = null;
                        if (HasContent)
                        {
                            _ = StartBrowserAsync();
                        }
                    }));
                    break;
            }
        }

        private void Browser_WebResourceRequested(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            var environment = ((CoreWebView2)sender).Environment;
            if (!e.Request.Uri.StartsWith(BaseUrl, StringComparison.Ordinal))
            {
                if (!e.Request.Uri.StartsWith("blob:", StringComparison.Ordinal) && !e.Request.Uri.StartsWith("data:", StringComparison.Ordinal))
                {
                    e.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", String.Empty);
                }

                return;
            }

            var uri = new Uri(e.Request.Uri);
            var path = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
            e.Response = GetResponse(environment, path, uri.Query) ?? GetFile(environment, path);
        }

        private static CoreWebView2WebResourceResponse GetFile(CoreWebView2Environment environment, string path)
        {
            var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + path);
            return resource == null
                ? CreateNotFound(environment)
                : environment.CreateWebResourceResponse(resource, 200, "OK", $"Content-Type: {GetContentType(path)}\r\nCache-Control: no-store");
        }

        private static string GetContentType(string path)
        {
            switch (Path.GetExtension(path))
            {
                case ".html":
                    return "text/html; charset=utf-8";
                case ".css":
                    return "text/css; charset=utf-8";
                case ".js":
                    return "text/javascript; charset=utf-8";
                case ".wasm":
                    return "application/wasm";
                default:
                    return "application/octet-stream";
            }
        }

        private void Browser_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            OnMessage(e.WebMessageAsJson);
        }

        protected void Send(object value)
        {
            webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(value, JsonOptions));
        }

        private void ShowMessage(string text, string details = null)
        {
            message.Text = details == null ? Lng.Elem(text) : Lng.Elem(text) + Environment.NewLine + details;
            message.Visible = true;
            message.BringToFront();
            OnFailed(message.Text);
        }
    }
}
