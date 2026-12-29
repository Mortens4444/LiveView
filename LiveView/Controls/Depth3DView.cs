using LiveView.Core.Services.Depth;
using Microsoft.Web.WebView2.Core;
using Mtf.LanguageService;
using System;
using System.Text.Json;

namespace LiveView.Controls
{
    /// <summary>Shows a camera picture as a surface that can be turned: every point is as far as it was measured or estimated. Where the distances are measured, two points can be clicked.</summary>
    public class Depth3DView : LocalPageView
    {
        private DepthResult depth;
        private int version;

        public Depth3DView()
            : base("depth.html")
        {
        }

        protected override bool HasContent => depth != null;

        /// <summary>The view stays where it was turned, unless the picture has another size.</summary>
        public void ShowDepth(DepthResult depth)
        {
            this.depth = depth;
            version++;
            if (IsPageReady)
            {
                SendDepth();
            }
            else
            {
                StartBrowser();
            }
        }

        protected override void OnMessage(string json)
        {
            using (var document = JsonDocument.Parse(json))
            {
                if (document.RootElement.GetProperty("type").GetString() == "ready")
                {
                    IsPageReady = true;
                    Send(new
                    {
                        type = "start",
                        texts = new
                        {
                            resetView = Lng.Elem("Look at it from the place of the camera"),
                            zoomIn = Lng.Elem("Zoom in"),
                            zoomOut = Lng.Elem("Zoom out"),
                            strength = Lng.Elem("Depth")
                        }
                    });
                    SendDepth();
                }
            }
        }

        protected override CoreWebView2WebResourceResponse GetResponse(CoreWebView2Environment environment, string path, string query)
        {
            switch (path)
            {
                case "depth/picture.jpg":
                    return CreateResponse(environment, depth.Picture, "image/jpeg");
                case "depth/depths.bin":
                    return CreateResponse(environment, depth.Depths, "application/octet-stream");
                default:
                    return null;
            }
        }

        private void SendDepth()
        {
            Send(new
            {
                type = "depth",
                version,
                width = depth.Width,
                height = depth.Height,
                focalLength = depth.FocalLength,
                centerX = depth.CenterX,
                centerY = depth.CenterY,
                isMeasured = depth.IsMeasured
            });
        }
    }
}
