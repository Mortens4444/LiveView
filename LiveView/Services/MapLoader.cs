using Database.Enums;
using Database.Interfaces;
using LiveView.Controls;
using LiveView.CustomEventArgs;
using LiveView.Dto;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Services.Coloring;
using Mtf.Controls;
using Mtf.LanguageService;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Services
{
    public class MapLoader
    {
        private static readonly Image cameraIcon = Properties.Resources.camera;

        private readonly Control mapContainer;
        private readonly ToolTip toolTip;

        public delegate void CameraObjectClickedEventHandler(CameraObjectClickedEventArgs e);
        public event CameraObjectClickedEventHandler CameraObjectClicked;

        public delegate void VideoSourceObjectClickedEventHandler(VideoSourceObjectClickedEventArgs e);
        public event VideoSourceObjectClickedEventHandler VideoSourceObjectClicked;

        public delegate void PresetObjectClickedEventHandler(PresetObjectClickedEventArgs e);
        public event PresetObjectClickedEventHandler PresetObjectClicked;

        private readonly IMapRepository mapRepository;
        private readonly IActionObjectRepository actionObjectRepository;
        private readonly ICameraRepository cameraRepository;
        private readonly IAgentRepository agentRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly MapObjectPictures mapObjectPictures;
        private readonly Dictionary<Control, CameraPicturePainter> painters = new Dictionary<Control, CameraPicturePainter>();
        private readonly List<CameraPictureSource> modelPictures = new List<CameraPictureSource>();
        private IMap3DView map3DView;
        private MapDto shownMap;

        /// <summary>The picture of the map in the dark mode, null: the map shows its own picture.</summary>
        private Bitmap darkPicture;

        public MapLoader(Control mapContainer, ToolTip toolTip, MapLoaderDependencies mapLoaderDependencies)
        {
            this.mapContainer = mapContainer;
            this.toolTip = toolTip;
            agentRepository = mapLoaderDependencies.AgentRepository;
            mapRepository = mapLoaderDependencies.MapRepository;
            actionObjectRepository = mapLoaderDependencies.ActionObjectRepository;
            cameraRepository = mapLoaderDependencies.CameraRepository;
            videoSourceRepository = mapLoaderDependencies.VideoSourceRepository;
            mapObjectPictures = mapLoaderDependencies.MapObjectPictures;
        }

        /// <summary>The pictures of every camera are on or off; null: as it was set in the map creator. Set it before the first map is shown, then use <see cref="ToggleCameraPictures"/>.</summary>
        public bool? ShowEveryPicture { get; set; }

        /// <summary>Another map is shown, or the pictures of the cameras were turned on or off.</summary>
        public event EventHandler Changed;

        /// <summary>Whether the map has an object whose camera picture can be turned on.</summary>
        public bool HasCameras => CameraObjects.Any();

        /// <summary>Whether the pictures of all cameras of the map are on. Not when only some of them were set to show it in the map creator.</summary>
        public bool ShowsEveryPicture => ShowEveryPicture ?? CameraObjects.All(mapObject => mapObject.ShowPicture);

        private IEnumerable<MapObjectDto> CameraObjects => shownMap == null
            ? Enumerable.Empty<MapObjectDto>()
            : shownMap.MapObjects.Where(mapObject => (mapObject.Position != null) == shownMap.HasModel && (mapObject.ShowPicture || OpensCamera(mapObject)));

        /// <summary>
        /// The pictures of every camera on, or off when all of them are on already. It is valid on every map; before the first call they are shown as they were set
        /// in the map creator.
        /// </summary>
        public void ToggleCameraPictures()
        {
            ShowEveryPicture = !ShowsEveryPicture;
            RefreshCameraPictures();
        }

        /// <summary>Shows the picture or the 3D model of the map with the objects that are on it.</summary>
        public void LoadMap(MapDto map)
        {
            if (map != null && map.HasModel)
            {
                LoadModel(map);
                return;
            }

            if (map == null || map.MapImage == null)
            {
                return;
            }
            if (map.OriginalWidth <= 0 || map.OriginalHeight <= 0)
            {
                throw new ArgumentException("Map dimensions must be positive.");
            }
            try
            {
                if (map.MapImage is Bitmap)
                {
                    using (new Bitmap(map.MapImage))
                    {
                        // Only a usable image can be copied.
                    }
                }
            }
            catch (Exception ex)
            {
                throw new ArgumentException("Invalid image format or corrupted image.", ex);
            }
            Clear();
            shownMap = map;
            mapContainer.SuspendLayout();
            var originalSize = new Size(map.OriginalWidth, map.OriginalHeight);
            var previousPicture = darkPicture;
            darkPicture = DarkMode.IsOn ? DarkPicture.Create(map.MapImage, SystemColors.Control) : null;
            if (mapContainer is MtfPictureBox pictureBox)
            {
                pictureBox.Image = darkPicture ?? map.MapImage;
                pictureBox.OriginalSize = originalSize;
            }
            else
            {
                mapContainer.BackgroundImage = darkPicture ?? map.MapImage;
                // Need Resize event handler
            }

            previousPicture?.Dispose();

            var mapObjects = map.MapObjects.Where(mapObject => mapObject.Position == null).ToList();
            foreach (var mapObject in mapObjects)
            {
                var mapObjectPanel = new TransparentPanel
                {
                    Location = mapObject.Location,
                    Size = mapObject.Size
                };

                // A camera without an image gets the camera icon; the other objects without one stay black: nobody would find them on the map.
                var image = mapObject.Image ?? (OpensCamera(mapObject) ? cameraIcon : null);
                mapObjectPanel.BackgroundImage = image;
                mapObjectPanel.BackColor = image == null ? Color.Black : Color.Transparent;
                mapObjectPanel.Move += (sender, e) => mapObjectPanel.Invalidate(); // Another part of the map is behind it.
                mapObjectPanel.BackgroundImageLayout = ImageLayout.Zoom;
                mapObjectPanel.MouseEnter += MapObjectPanel_MouseEnter;
                mapObjectPanel.Click += MapObjectPanel_Click;
                mapObjectPanel.Tag = mapObject;

                mapContainer.Controls.Add(mapObjectPanel);
            }
            var controlsLocationAndSize = mapObjects.Select(mo => new Mtf.Controls.Models.LocationAndSize(mo.Location.X, mo.Location.Y, mo.Size.Width, mo.Size.Height)).ToList();

            if (mapContainer is MtfPictureBox mtfPictureBox)
            {
                MtfPictureBox.RelocateControls(mtfPictureBox, originalSize, controlsLocationAndSize);
            }
            mapContainer.Tag = (map, controlsLocationAndSize);
            mapContainer.ResumeLayout();
            mapContainer.Refresh();
            ShowCameraPictures();
        }

        /// <summary>Removes the objects and the 3D model of the map, and closes the streams of its cameras.</summary>
        public void Clear()
        {
            shownMap = null;
            HideCameraPictures();
            mapContainer.Controls.Clear();
            if (map3DView != null && map3DView.Visible)
            {
                map3DView.Visible = false;
                map3DView.ShowObjects(Array.Empty<Map3DObject>());
                map3DView.ShowModel(null, false);
            }

            OnChanged();
        }

        /// <summary>The live pictures of the cameras again: another user may view other cameras.</summary>
        public void RefreshCameraPictures()
        {
            HideCameraPictures();
            ShowCameraPictures();
        }

        /// <summary>Over the picture of the map, in the same place.</summary>
        protected virtual IMap3DView CreateMap3DView()
        {
            var view = new Map3DView { Bounds = mapContainer.Bounds, Dock = mapContainer.Dock, Anchor = mapContainer.Anchor };
            mapContainer.Parent.Controls.Add(view);
            view.BringToFront();
            return view;
        }

        private void LoadModel(MapDto map)
        {
            var model = mapRepository.SelectModel((int)map.Id);
            Clear();
            shownMap = map;
            if (map3DView == null)
            {
                map3DView = CreateMap3DView();
                map3DView.ObjectClicked += Map3DView_ObjectClicked;
            }

            map3DView.Visible = true;
            map3DView.ShowModel(model, false);
            ShowCameraPictures();
        }

        private void ShowCameraPictures()
        {
            if (shownMap == null)
            {
                return;
            }

            if (shownMap.HasModel)
            {
                map3DView.ShowObjects(shownMap.MapObjects.Where(mapObject => mapObject.Position != null).Select(ToMap3DObject).ToList());
                OnChanged();
                return;
            }

            foreach (Control control in mapContainer.Controls)
            {
                if (control.Tag is MapObjectDto mapObject && OpenCameraPicture(mapObject) is CameraPictureSource source)
                {
                    painters.Add(control, new CameraPicturePainter(control, source));
                }
            }

            OnChanged();
        }

        private void OnChanged()
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>The small buttons of the presets are not among them: with a picture they could not be recognized.</summary>
        private static bool OpensCamera(MapObjectDto mapObject)
        {
            return mapObject.ActionType == MapActionType.OpenCamera || mapObject.ActionType == MapActionType.OpenVideoSource;
        }

        private void HideCameraPictures()
        {
            foreach (var painter in painters.Values)
            {
                painter.Dispose();
            }
            painters.Clear();

            foreach (var modelPicture in modelPictures)
            {
                modelPicture.Dispose();
            }
            modelPictures.Clear();
        }

        private Map3DObject ToMap3DObject(MapObjectDto mapObject)
        {
            var picture = OpenCameraPicture(mapObject);
            if (picture != null)
            {
                modelPictures.Add(picture);
            }

            return new Map3DObject
            {
                Id = mapObject.Id.ToString(CultureInfo.InvariantCulture),
                Position = mapObject.Position.Value,
                Width = mapObject.Size.Width,
                Height = mapObject.Size.Height,
                Comment = mapObject.Comment,
                Image = ImageConverter.ImageToByteArray(mapObject.Image),
                Picture = picture
            };
        }

        private CameraPictureSource OpenCameraPicture(MapObjectDto mapObject)
        {
            var show = ShowEveryPicture == null ? mapObject.ShowPicture : ShowEveryPicture.Value && (mapObject.ShowPicture || OpensCamera(mapObject));
            return show ? mapObjectPictures.Open(mapObject.ActionType, mapObject.ActionReferencedId) : null;
        }

        private void Map3DView_ObjectClicked(object sender, string id)
        {
            var mapObject = shownMap?.MapObjects.FirstOrDefault(item => item.Position != null && item.Id.ToString(CultureInfo.InvariantCulture) == id);
            if (mapObject != null)
            {
                RunAction(mapObject);
            }
        }

        protected virtual void OnCameraObjectClicked(CameraObjectClickedEventArgs e)
        {
            CameraObjectClicked?.Invoke(e);
        }

        protected virtual void OnVideoSourceObjectClicked(VideoSourceObjectClickedEventArgs e)
        {
            VideoSourceObjectClicked?.Invoke(e);
        }

        protected virtual void OnPresetObjectClicked(PresetObjectClickedEventArgs e)
        {
            PresetObjectClicked?.Invoke(e);
        }

        private void MapObjectPanel_MouseEnter(object sender, EventArgs e)
        {
            var mapObjectPanel = (TransparentPanel)sender;
            if (mapObjectPanel == null)
            {
                return;
            }
            var mapObject = (MapObjectDto)mapObjectPanel.Tag;
            if (mapObject == null)
            {
                return;
            }

            // Under the comment, why the picture of the camera is missing.
            var message = painters.TryGetValue(mapObjectPanel, out var painter) ? painter.Message : null;
            var text = message == null ? mapObject.Comment : $"{mapObject.Comment}{Environment.NewLine}{Lng.Elem(message)}".Trim();
            if (text != String.Empty)
            {
                toolTip.SetToolTip(mapObjectPanel, text);
            }
        }

        private void MapObjectPanel_Click(Object sender, EventArgs e)
        {
            var mapObjectPanel = (TransparentPanel)sender;
            if (mapObjectPanel == null)
            {
                return;
            }
            var mapObject = (MapObjectDto)mapObjectPanel.Tag;
            if (mapObject == null)
            {
                return;
            }
            RunAction(mapObject);
        }

        private void RunAction(MapObjectDto mapObject)
        {
            switch (mapObject.ActionType)
            {
                case MapActionType.OpenCamera:
                    var camera = cameraRepository.Select(mapObject.ActionReferencedId);
                    if (camera != null)
                    {
                        OnCameraObjectClicked(new CameraObjectClickedEventArgs(camera));
                    }
                    break;
                case MapActionType.OpenVideoSource:
                    var videoSourceModel = videoSourceRepository.Select(mapObject.ActionReferencedId);
                    if (videoSourceModel == null)
                    {
                        // The video source has been deleted since the map was saved.
                        break;
                    }
                    var agent = agentRepository.Select(videoSourceModel.AgentId);
                    if (agent == null)
                    {
                        break;
                    }
                    var videoSource = new VideoSourceDto
                    {
                        EndPoint = $"{agent.ServerIp}:0",
                        Name = videoSourceModel.Name
                    };
                    OnVideoSourceObjectClicked(new VideoSourceObjectClickedEventArgs(videoSource));
                    break;
                case MapActionType.GoToPreset:
                    OnPresetObjectClicked(new PresetObjectClickedEventArgs(cameraRepository.Select(mapObject.ActionReferencedId), mapObject.FunctionId));
                    break;
                case MapActionType.OpenMap:
                    var map = mapRepository.Select(mapObject.ActionReferencedId);
                    if (map != null)
                    {
                        LoadMap(MapDto.FromModel(map, actionObjectRepository));
                    }
                    break;
            }
        }
    }
}
