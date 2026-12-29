using LiveView.Dto;
using LiveView.Interfaces;
using Microsoft.Web.WebView2.Core;
using Mtf.LanguageService;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace LiveView.Controls
{
    /// <summary>
    /// Shows the 3D model of a map (with the objects of the map) or of a profile with three.js.
    /// </summary>
    [ToolboxItem(false)]
    public class Map3DView : LocalPageView, IMap3DView
    {
        private readonly Dictionary<string, LivePicture> livePictures = new Dictionary<string, LivePicture>();
        private byte[] model;
        private int modelVersion;
        private int pictureVersion;
        private bool editable;
        private IReadOnlyCollection<Map3DObject> objects = Array.Empty<Map3DObject>();

        public Map3DView()
            : base("index.html")
        {
        }

        public event EventHandler<string> ObjectClicked;

        public event EventHandler<(string Id, Point Location)> ObjectMenuRequested;

        public event EventHandler<(string Id, Map3DPoint Position, Size Size)> ObjectChanged;

        public event EventHandler<Map3DPoint> PointPicked;

        /// <summary>The model is on the screen (null), or it could not be shown (the reason, in English).</summary>
        public event EventHandler<string> ModelShown;

        protected override bool HasContent => model != null;

        public void ShowModel(byte[] model, bool editable)
        {
            this.model = model;
            this.editable = editable;
            modelVersion++;
            if (IsPageReady)
            {
                SendModel();
            }
            else if (model != null)
            {
                StartBrowser();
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

            if (IsPageReady)
            {
                SendObjects();
            }
        }

        public void PickPoint(Point? location)
        {
            if (IsPageReady)
            {
                Send(new { type = "pick", x = location?.X, y = location?.Y });
            }
        }

        protected override CoreWebView2WebResourceResponse GetResponse(CoreWebView2Environment environment, string path, string query)
        {
            if (path == "model.glb")
            {
                return model == null ? CreateNotFound(environment) : CreateResponse(environment, model, "model/gltf-binary");
            }

            return path.StartsWith("picture/", StringComparison.Ordinal) ? GetPicture(environment, path.Substring("picture/".Length), query) : null;
        }

        /// <summary>The latest picture of the camera of an object; no content when the page has it already, or when there is no picture.</summary>
        private CoreWebView2WebResourceResponse GetPicture(CoreWebView2Environment environment, string id, string query)
        {
            if (!livePictures.TryGetValue(id, out var livePicture))
            {
                return CreateNotFound(environment);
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

        protected override void OnFailed(string reason)
        {
            ModelShown?.Invoke(this, reason);
        }

        protected override void OnMessage(string json)
        {
            var received = JsonSerializer.Deserialize<PageMessage>(json, JsonOptions);
            switch (received.Type)
            {
                case "ready":
                    IsPageReady = true;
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
