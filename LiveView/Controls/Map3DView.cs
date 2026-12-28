using LiveView.Dto;
using LiveView.Interfaces;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Mtf.LanguageService;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Controls
{
    /// <summary>
    /// Shows the 3D model of a map (with the objects of the map) or of a profile with WebView2 and three.js. The page (Resources\Map3D) and everything it asks for come from this process,
    /// on a host name that does not exist: nothing is read from the network or from the disk.
    /// </summary>
    [ToolboxItem(false)]
    public class Map3DView : UserControl, IMap3DView
    {
        /// <summary>The top level domain "invalid" is reserved: it can never be the name of a real server.</summary>
        private const string BaseUrl = "https://map3d.liveview.invalid/";
        private const string ResourcePrefix = "Map3D/";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private readonly Label message = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Visible = false };
        private readonly Dictionary<string, LivePicture> livePictures = new Dictionary<string, LivePicture>();
        private WebView2 webView;
        private bool pageReady;
        private byte[] model;
        private int modelVersion;
        private int pictureVersion;
        private bool editable;
        private IReadOnlyCollection<Map3DObject> objects = Array.Empty<Map3DObject>();

        public Map3DView()
        {
            Controls.Add(message);
        }

        public event EventHandler<string> ObjectClicked;

        public event EventHandler<(string Id, Point Location)> ObjectMenuRequested;

        public event EventHandler<(string Id, Map3DPoint Position, Size Size)> ObjectChanged;

        public event EventHandler<Map3DPoint> PointPicked;

        /// <summary>The model is on the screen (null), or it could not be shown (the reason, in English).</summary>
        public event EventHandler<string> ModelShown;

        /// <summary>The folder of the browser data (cache). The program folder is read-only for the users.</summary>
        private static string UserDataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sziltech", "LiveView", "WebView2");

        public void ShowModel(byte[] model, bool editable)
        {
            this.model = model;
            this.editable = editable;
            modelVersion++;
            if (pageReady)
            {
                SendModel();
            }
            else if (model != null && webView == null)
            {
                _ = StartBrowserAsync();
            }
        }

        public void ShowObjects(IReadOnlyCollection<Map3DObject> objects)
        {
            this.objects = objects ?? Array.Empty<Map3DObject>();
            livePictures.Clear();
            foreach (var mapObject in this.objects.Where(mapObject => mapObject.Picture != null))
            {
                livePictures[mapObject.Id] = new LivePicture { Source = mapObject.Picture };
            }

            if (pageReady)
            {
                SendObjects();
            }
        }

        public void PickPoint(Point? location)
        {
            if (pageReady)
            {
                Send(new { type = "pick", x = location?.X, y = location?.Y });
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
                webView.CoreWebView2.Navigate(BaseUrl + "index.html");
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
                    // The page asks for the model and the objects again when it is ready.
                    pageReady = false;
                    BeginInvoke(new Action(() => webView?.CoreWebView2?.Reload()));
                    break;
                case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                    // The browser cannot be used any more: a new one is started.
                    pageReady = false;
                    BeginInvoke(new Action(() =>
                    {
                        Controls.Remove(webView);
                        webView.Dispose();
                        webView = null;
                        if (model != null)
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
            if (path == "model.glb")
            {
                e.Response = model == null
                    ? environment.CreateWebResourceResponse(null, 404, "Not Found", String.Empty)
                    : environment.CreateWebResourceResponse(new MemoryStream(model, false), 200, "OK", "Content-Type: model/gltf-binary\r\nCache-Control: no-store");
            }
            else if (path.StartsWith("picture/", StringComparison.Ordinal))
            {
                e.Response = GetPicture(environment, path.Substring("picture/".Length), uri.Query);
            }
            else
            {
                var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + path);
                e.Response = resource == null
                    ? environment.CreateWebResourceResponse(null, 404, "Not Found", String.Empty)
                    : environment.CreateWebResourceResponse(resource, 200, "OK", $"Content-Type: {GetContentType(path)}\r\nCache-Control: no-store");
            }
        }

        /// <summary>The latest picture of the camera of an object; no content when the page has it already, or when there is no picture.</summary>
        private CoreWebView2WebResourceResponse GetPicture(CoreWebView2Environment environment, string id, string query)
        {
            if (!livePictures.TryGetValue(id, out var livePicture))
            {
                return environment.CreateWebResourceResponse(null, 404, "Not Found", String.Empty);
            }

            var latest = livePicture.Source.Latest;
            var latestMessage = livePicture.Source.Message;
            if (livePicture.Version == 0 || !ReferenceEquals(latest, livePicture.Picture) || latestMessage != livePicture.Message)
            {
                livePicture.Picture = latest;
                livePicture.Message = latestMessage;
                livePicture.Version = ++pictureVersion;
            }

            var headers = $"Cache-Control: no-store\r\nX-Version: {livePicture.Version}\r\nX-Message: {(latestMessage == null ? String.Empty : Uri.EscapeDataString(Lng.Elem(latestMessage)))}";
            return latest == null || query == $"?version={livePicture.Version}"
                ? environment.CreateWebResourceResponse(null, 204, "No Content", headers)
                : environment.CreateWebResourceResponse(new MemoryStream(latest, false), 200, "OK", headers + "\r\nContent-Type: application/octet-stream");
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
            var received = JsonSerializer.Deserialize<PageMessage>(e.WebMessageAsJson, JsonOptions);
            switch (received.Type)
            {
                case "ready":
                    pageReady = true;
                    Send(new
                    {
                        type = "start",
                        texts = new
                        {
                            loading = Lng.Elem("The 3D model is loading…"),
                            failed = Lng.Elem("The 3D model could not be loaded."),
                            resetView = Lng.Elem("Show the whole model"),
                            zoom = Lng.Elem("Zoom"),
                            zoomIn = Lng.Elem("Zoom in"),
                            zoomOut = Lng.Elem("Zoom out"),
                            @object = Lng.Elem("Object"),
                            moving = Lng.Elem("It can be on the model or next to it. Hold down Shift to lift it.")
                        }
                    });
                    SendObjects();
                    SendModel();
                    break;
                case "loaded":
                    ModelShown?.Invoke(this, null);
                    break;
                case "failed":
                    ModelShown?.Invoke(this, received.Message);
                    break;
                case "click":
                    // After the handler of the browser: opening a window or a message box in it would block the browser.
                    BeginInvoke(new Action(() => ObjectClicked?.Invoke(this, received.Id)));
                    break;
                case "menu":
                    BeginInvoke(new Action(() => ObjectMenuRequested?.Invoke(this, (received.Id, new Point(received.X, received.Y)))));
                    break;
                case "changed":
                    ObjectChanged?.Invoke(this, (received.Id, received.GetPosition(), new Size(received.Width, received.Height)));
                    break;
                case "picked":
                    PointPicked?.Invoke(this, received.GetPosition());
                    break;
            }
        }

        private void SendModel()
        {
            if (model == null)
            {
                Send(new { type = "clear" });
            }
            else
            {
                Send(new { type = "model", version = modelVersion, editable });
            }
        }

        private void SendObjects()
        {
            Send(new
            {
                type = "objects",
                objects = objects.Select(mapObject => new
                {
                    id = mapObject.Id,
                    position = new[] { mapObject.Position.X, mapObject.Position.Y, mapObject.Position.Z },
                    width = mapObject.Width,
                    height = mapObject.Height,
                    comment = mapObject.Comment,
                    image = mapObject.Image == null ? null : "data:image/png;base64," + Convert.ToBase64String(mapObject.Image),
                    live = mapObject.Picture != null
                })
            });
        }

        private void Send(object value)
        {
            webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(value, JsonOptions));
        }

        private void ShowMessage(string text, string details = null)
        {
            message.Text = details == null ? Lng.Elem(text) : Lng.Elem(text) + Environment.NewLine + details;
            message.Visible = true;
            message.BringToFront();
            ModelShown?.Invoke(this, message.Text);
        }

        /// <summary>What the page has got of the picture of a camera.</summary>
        private sealed class LivePicture
        {
            public Services.CameraPictureSource Source { get; set; }

            public byte[] Picture { get; set; }

            public string Message { get; set; }

            public int Version { get; set; }
        }

        private sealed class PageMessage
        {
            public string Type { get; set; }

            public string Id { get; set; }

            public string Message { get; set; }

            public int X { get; set; }

            public int Y { get; set; }

            public int Width { get; set; }

            public int Height { get; set; }

            public double[] Position { get; set; }

            public Map3DPoint GetPosition()
            {
                return new Map3DPoint(Position[0], Position[1], Position[2]);
            }
        }
    }
}
