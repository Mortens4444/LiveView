using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Dto;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Mtf.Controls;
using Mtf.Database.Interfaces;
using Mtf.Extensions;
using Mtf.LanguageService;
using Mtf.MessageBoxes.Enums;
using Mtf.Permissions.Enums;
using Mtf.Permissions.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class MapCreatorPresenter : BasePresenter
    {
        private const string MapHasBeenCreated = "Map '{0}' has been created.";
        private const string MapHasBeenUpdated = "Map '{0}' has been updated.";
        private const string MapHasBeenDeleted = "Map '{0}' has been deleted.";
        private readonly IAgentRepository agentRepository;
        private readonly IVideoServerRepository videoServerRepository;
        private readonly ICameraRepository cameraRepository;
        private readonly ICameraFunctionRepository cameraFunctionRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly IGridCameraRepository gridCameraRepository;
        private readonly IMapRepository mapRepository;
        private readonly IActionObjectRepository actionObjectRepository;
        private readonly IMapActionObjectRepository mapActionObjectRepository;
        private readonly ILogger<MapCreator> logger;
        private readonly PermissionManager<User> permissionManager;
        private readonly ReadOnlyCollection<GridCamera> gridCameras;
        private readonly Dictionary<Control, MapObjectPlacement> placements = new Dictionary<Control, MapObjectPlacement>();
        private readonly List<int> deletedObjectIds = new List<int>();
        private Mtf.Controls.Models.LocationAndSize imageLocationAndSize;
        private IMapCreatorView view;
        private Map loadedMap;
        private Image image;

        public MapCreatorPresenter(MapCreatorPresenterDependencies dependencies)
            : base(dependencies)
        {
            agentRepository = dependencies.AgentRepository;
            videoServerRepository = dependencies.VideoServerRepository;
            cameraRepository = dependencies.CameraRepository;
            cameraFunctionRepository = dependencies.CameraFunctionRepository;
            gridCameraRepository = dependencies.GridCameraRepository;
            mapRepository = dependencies.MapRepository;
            actionObjectRepository = dependencies.ActionObjectRepository;
            mapActionObjectRepository = dependencies.MapActionObjectRepository;
            videoSourceRepository = dependencies.VideoSourceRepository;
            logger = dependencies.Logger;
            permissionManager = dependencies.PermissionManager;

            gridCameras = gridCameraRepository.SelectAll();
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IMapCreatorView;
        }

        public void AddObject(DragEventArgs e = null)
        {
            if (e?.Data.GetData(typeof(MovableSizablePanel)) is MovableSizablePanel sourcePanel)
            {
                var location = view.PCanvas.PointToClient(new Point(e.X, e.Y));
                AddPanel(location, sourcePanel);
            }
            else
            {
                var location = new Point(10, 10);
                AddPanel(location, view.PTemplate);
            }
        }

        private void AddPanel(Point location, MovableSizablePanel sourcePanel)
        {
            var clonedPanel = sourcePanel.Clone(location);
            clonedPanel.ContextMenuStrip = view.CmsObjectMenu;
            view.PCanvas.Controls.Add(clonedPanel);
        }

        public override void Load()
        {
            var maps = mapRepository.SelectAll();
            view.CbMap.AddItemsAndSelectFirst(maps);
            view.TsmiOpenMap.DropDownItems.Clear();
            foreach (var map in maps)
            {
                var mapItem = new ToolStripMenuItem(map.ToString())
                {
                    Tag = map
                };
                mapItem.Click += MapObjectMenuItem_Click;
                view.TsmiOpenMap.DropDownItems.Add(mapItem);
            }

            var cameras = cameraRepository.SelectAll();
            var videoServers = videoServerRepository.SelectAll();
            CameraListProvider.PopulateMenuItems(
                view.TsmiOpenCamera,
                videoServers,
                videoServer => videoServer.ToString(),
                videoServer => cameras.Where(c => c.VideoServerId == videoServer.Id),
                camera => camera.ToString(),
                MapObjectMenuItem_Click
            );
            LoadPresetMenu(cameras);
        }

        /// <summary>The cameras with their "PTZ load preset N position" custom commands (camera properties, Custom commands tab).</summary>
        private void LoadPresetMenu(IEnumerable<Camera> cameras)
        {
            view.TsmiGoToPreset.DropDownItems.Clear();
            var presets = cameraFunctionRepository.SelectAll()
                .Where(cameraFunction => cameraFunction.FunctionId >= CameraFunctionType.PTZ_Load_Preset_0 && cameraFunction.FunctionId <= CameraFunctionType.PTZ_Load_Preset_20)
                .ToLookup(cameraFunction => cameraFunction.CameraId);

            foreach (var camera in cameras.Where(camera => presets.Contains(camera.Id)))
            {
                var cameraItem = new ToolStripMenuItem(camera.ToString());
                foreach (var preset in presets[camera.Id].DistinctBy(preset => preset.FunctionId).OrderBy(preset => preset.FunctionId))
                {
                    var presetItem = new ToolStripMenuItem(Lng.Elem(preset.FunctionId.GetDescription()))
                    {
                        Tag = preset
                    };
                    presetItem.Click += MapObjectMenuItem_Click;
                    cameraItem.DropDownItems.Add(presetItem);
                }
                view.TsmiGoToPreset.DropDownItems.Add(cameraItem);
            }

            if (view.TsmiGoToPreset.DropDownItems.Count == 0)
            {
                view.TsmiGoToPreset.DropDownItems.Add(new ToolStripMenuItem(Lng.Elem("No camera has a preset command (camera properties, Custom commands)")) { Enabled = false });
            }
        }

        public void SetImageLocationAndSize()
        {
            imageLocationAndSize = MtfPictureBox.GetImageLocationAndSize(view.PCanvas.BackgroundImage, view.PCanvas.Size, PictureBoxSizeMode.Zoom);
        }

        private void MapObjectMenuItem_Click(object sender, EventArgs e)
        {
            if (sender is ToolStripMenuItem menuItem && (menuItem.Tag is Camera || menuItem.Tag is VideoSourceDto || menuItem.Tag is CameraFunction))
            {
                var dropDownMenu = menuItem.GetCurrentParent() as ToolStripDropDownMenu;
                var contextMenu = dropDownMenu?.OwnerItem?.OwnerItem?.OwnerItem?.Owner as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is MovableSizablePanel movableSizablePanel)
                {
                    movableSizablePanel.Tag = menuItem.Tag;
                }
            }
            else if (sender is ToolStripMenuItem mapMenuItem && mapMenuItem.Tag is Map)
            {
                var dropDownMenu = mapMenuItem.GetCurrentParent() as ToolStripDropDownMenu;
                var contextMenu = dropDownMenu?.OwnerItem?.OwnerItem?.Owner as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is MovableSizablePanel movableSizablePanel)
                {
                    movableSizablePanel.Tag = mapMenuItem.Tag;
                }
            }
        }

        public void SelectMap()
        {
            if (view.CbMap.SelectedItem is Map map)
            {
                var mapObjects = actionObjectRepository.SelectWhere(new { map.Id });
                view.RtbComment.Text = map.Comment;
                loadedMap = map;
                Load(map, mapObjects);
            }
        }

        private void Load(Map map, ReadOnlyCollection<ActionObject> mapObjects)
        {
            ClearObjects();
            deletedObjectIds.Clear();
            view.PCanvas.BackgroundImage = Services.ImageConverter.ByteArrayToImage(map.MapImage);

            foreach (ActionObject mapObject in mapObjects)
            {
                var panel = new MovableSizablePanel
                {
                    Name = mapObject.Id.ToString(),
                    Size = new Size(mapObject.Width, mapObject.Height),
                    BackColor = Color.Gold,
                    BorderStyle = BorderStyle.None,
                    CanMove = true,
                    CanSize = true,
                    Location = new Point((imageLocationAndSize?.Left ?? 0) + mapObject.X, (imageLocationAndSize?.Top ?? 0) + mapObject.Y),
                    ContextMenuStrip = view.CmsObjectMenu,
                    Text = mapObject.Comment,
                    BackgroundImage = Services.ImageConverter.ByteArrayToImage(mapObject.Image),
                    BackgroundImageLayout = ImageLayout.Zoom
                };
                switch (mapObject.ActionType)
                {
                    case MapActionType.OpenMap:
                        panel.Tag = mapRepository.Select(mapObject.ActionReferencedId);
                        break;
                    case MapActionType.OpenCamera:
                        panel.Tag = cameraRepository.Select(mapObject.ActionReferencedId);
                        break;
                    case MapActionType.GoToPreset:
                        if (mapObject.FunctionId is CameraFunctionType functionType)
                        {
                            panel.Tag = new CameraFunction { CameraId = mapObject.ActionReferencedId, FunctionId = functionType };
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
                        panel.Tag = videoSource;
                        break;
                }
                view.PCanvas.Controls.Add(panel);
                if (map.OriginalWidth > 0 && map.OriginalHeight > 0)
                {
                    placements[panel] = new MapObjectPlacement
                    {
                        BoundsOnImage = new Rectangle(mapObject.X, mapObject.Y, mapObject.Width, mapObject.Height),
                        ImageSize = new Size(map.OriginalWidth, map.OriginalHeight),
                        ShownBounds = panel.Bounds
                    };
                }
            }
            PlaceObjects(imageLocationAndSize);
        }

        private void ClearObjects()
        {
            view.PCanvas.Controls.Clear();
            placements.Clear();
        }

        public void DeleteMap()
        {
            if (view.CbMap.SelectedItem is Map map)
            {
                if (!ShowConfirm("Are you sure you want to delete this map?", Decide.No))
                {
                    return;
                }

                mapRepository.Delete(map.Id);
                logger.LogInfo(MapManagementPermissions.Delete, MapHasBeenDeleted, map);
                CreateNewMap();
                Load();
            }
            else
            {
                ShowError("No map has been selected.");
            }
        }

        public void LoadMapImage()
        {
            if (view.OpenFileDialog.ShowDialog() == DialogResult.OK)
            {
                image = Image.FromFile(view.OpenFileDialog.FileName);
                view.PCanvas.BackgroundImage = image;

                // The objects of the previous image are deleted from the database too when the map is saved.
                foreach (Control control in view.PCanvas.Controls)
                {
                    MarkAsDeleted(control);
                }
                ClearObjects();
            }
        }

        public void CreateNewMap()
        {
            view.CbMap.SelectedIndex = -1;
            view.CbMap.Text = String.Empty;
            view.RtbComment.Text = String.Empty;
            ClearObjects();
            deletedObjectIds.Clear();
            loadedMap = null;
            view.PCanvas.BackgroundImage = null;
        }

        public bool SaveMap()
        {
            if (imageLocationAndSize == null)
            {
                ShowError("Load an image for the map before saving it.");
                return false;
            }

            int mapId;
            var map = GetMap();
            var existingMap = GetMapToUpdate();

            // The form requires only one of the two permissions.
            var requiredPermission = existingMap == null ? MapManagementPermissions.Create : MapManagementPermissions.Update;
            if (permissionManager.HasPermission(requiredPermission) != AccessResult.Allowed)
            {
                var message = Lng.FormattedElem(existingMap == null ? "User '{0}' has no permission to create map." : "User '{0}' has no permission to modify map.", args: permissionManager.CurrentUser);
                logger.LogError(message);
                throw new UnauthorizedAccessException(message);
            }

            if (existingMap != null)
            {
                map.Id = existingMap.Id;
                mapId = map.Id;
                mapRepository.Update(map);
                logger.LogInfo(MapManagementPermissions.Update, MapHasBeenUpdated, map);

                foreach (var deletedObjectId in deletedObjectIds)
                {
                    actionObjectRepository.Delete(deletedObjectId);
                }
                deletedObjectIds.Clear();
            }
            else
            {
                mapId = mapRepository.InsertAndReturnId<int>(map);
                logger.LogInfo(MapManagementPermissions.Create, MapHasBeenCreated, map);
            }

            foreach (Control control in view.PCanvas.Controls)
            {
                var mapObject = GetMapObject(control);

                // A new map gets its own copy of the objects of the map it was made from.
                if (existingMap != null && Int32.TryParse(control.Name, out var id))
                {
                    mapObject.Id = id;
                    actionObjectRepository.Update(mapObject);
                }
                else
                {
                    var mapObjectId = actionObjectRepository.InsertAndReturnId<int>(mapObject);
                    ((IRepository<MapActionObject, int>)mapActionObjectRepository).Insert(new MapActionObject
                    {
                        MapId = mapId,
                        ActionObjectId = mapObjectId
                    });
                }
            }

            return true;
        }

        /// <summary>The map to update, or null to save a new map. Typing into the name box clears its selected item, so a missing selection can also mean a renamed map.</summary>
        private Map GetMapToUpdate()
        {
            if (view.CbMap.SelectedItem is Map selectedMap)
            {
                return selectedMap;
            }

            if (loadedMap == null || loadedMap.Name == view.CbMap.Text)
            {
                return loadedMap;
            }

            var question = Lng.FormattedElem("Do you want to rename the map '{0}' to '{1}'? Choose No to save it as a new map.", args: new object[] { loadedMap.Name, view.CbMap.Text });
            return view.ShowConfirm(Lng.Elem("Confirmation"), question, Decide.No) ? loadedMap : null;
        }

        private ActionObject GetMapObject(Control control)
        {
            byte[] mapObjectImage;
            try
            {
                mapObjectImage = Services.ImageConverter.ImageToByteArray(control.BackgroundImage);
            }
            catch
            {
                mapObjectImage = null;
            }
            var mapObject = new ActionObject
            {
                Comment = control.Text,
                X = control.Location.X - imageLocationAndSize.Left,
                Y = control.Location.Y - imageLocationAndSize.Top,
                Width = control.Size.Width,
                Height = control.Size.Height,
                Image = mapObjectImage
            };
            if (control.Tag is Camera camera)
            {
                mapObject.ActionType = MapActionType.OpenCamera;
                mapObject.ActionReferencedId = camera.Id;
            }
            else if (control.Tag is VideoSourceDto videoSource)
            {
                mapObject.ActionType = MapActionType.OpenVideoSource;
                var videoSourceInfo = videoSourceRepository.SelectVideoSourceAndAgentInfoByName(videoSource.Agent.ServerIp, videoSource.Name);
                var agent = videoSourceInfo?.Item1;
                var video = videoSourceInfo?.Item2;
                mapObject.ActionReferencedId = video?.Id ?? 0;
            }
            else if (control.Tag is CameraFunction preset)
            {
                // The camera and the preset, not the id of the command: a command added again (e.g. with another URL) gets a new id.
                mapObject.ActionType = MapActionType.GoToPreset;
                mapObject.ActionReferencedId = preset.CameraId;
                mapObject.FunctionId = preset.FunctionId;
            }
            else if (control.Tag is Map actualMap)
            {
                mapObject.ActionType = MapActionType.OpenMap;
                mapObject.ActionReferencedId = actualMap.Id;
            }
            else
            {
                mapObject.ActionType = MapActionType.NoAction;
            }

            return mapObject;
        }

        private Map GetMap()
        {
            return new Map
            {
                Name = view.CbMap.Text,
                Comment = view.RtbComment.Text,
                // A failed conversion must not be saved as a missing image: it would delete the image of the map.
                MapImage = Services.ImageConverter.ImageToByteArray(view.PCanvas.BackgroundImage),
                OriginalHeight = imageLocationAndSize.Height,
                OriginalWidth = imageLocationAndSize.Width
            };
        }

        public static void SetDragEffect(DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(typeof(MovableSizablePanel)) ? DragDropEffects.Move : DragDropEffects.None;
        }

        public static void AddCommentToPanel(object sender)
        {
            if (sender is ToolStripTextBox menuTextBox)
            {
                var dropDownMenu = menuTextBox.GetCurrentParent() as ToolStripDropDownMenu;
                var contextMenu = dropDownMenu?.OwnerItem?.Owner as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is MovableSizablePanel movableSizablePanel)
                {
                    movableSizablePanel.Text = menuTextBox.Text;
                }
            }
        }

        public static void LoadCommentFromPanel(object sender)
        {
            if (sender is ToolStripMenuItem menuitem)
            {
                var contextMenu = menuitem.GetCurrentParent() as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is MovableSizablePanel movableSizablePanel)
                {
                    menuitem.DropDownItems[0].Text = movableSizablePanel.Text;
                }
            }
        }

        public void DeleteMapObject(object sender)
        {
            if (sender is ToolStripMenuItem menuitem)
            {
                var contextMenu = menuitem.GetCurrentParent() as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is MovableSizablePanel movableSizablePanel)
                {
                    MarkAsDeleted(movableSizablePanel);
                    placements.Remove(movableSizablePanel);
                    movableSizablePanel.Parent.Controls.Remove(movableSizablePanel);
                }
            }
        }

        /// <summary>The name of an object loaded from the database is its id. It is deleted from the database when the map is saved.</summary>
        private void MarkAsDeleted(Control mapObject)
        {
            if (Int32.TryParse(mapObject.Name, out var id))
            {
                deletedObjectIds.Add(id);
            }
        }

        public void SetMapIcon(object sender)
        {
            if (sender is ToolStripMenuItem menuitem)
            {
                var dropDownMenu = menuitem.GetCurrentParent() as ToolStripDropDownMenu;
                var contextMenu = dropDownMenu?.OwnerItem?.Owner as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is MovableSizablePanel movableSizablePanel)
                {
                    movableSizablePanel.BackgroundImage = view.IlImages.Images[1];
                    movableSizablePanel.BackgroundImageLayout = ImageLayout.Zoom;
                }
            }
        }

        public void SetCameraIcon(object sender)
        {
            if (sender is ToolStripMenuItem menuitem)
            {
                var dropDownMenu = menuitem.GetCurrentParent() as ToolStripDropDownMenu;
                var contextMenu = dropDownMenu?.OwnerItem?.Owner as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is MovableSizablePanel movableSizablePanel)
                {
                    movableSizablePanel.BackgroundImage = view.IlImages.Images[0];
                    movableSizablePanel.BackgroundImageLayout = ImageLayout.Zoom;
                }
            }
        }

        public void SetCustomImage(object sender)
        {
            if (sender is ToolStripMenuItem menuitem)
            {
                var dropDownMenu = menuitem.GetCurrentParent() as ToolStripDropDownMenu;
                var contextMenu = dropDownMenu?.OwnerItem?.Owner as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is MovableSizablePanel movableSizablePanel)
                {
                    if (view.OpenFileDialog.ShowDialog() == DialogResult.OK)
                    {
                        image = Image.FromFile(view.OpenFileDialog.FileName);
                        movableSizablePanel.BackgroundImage = image;
                        movableSizablePanel.BackgroundImageLayout = ImageLayout.Zoom;
                    }
                }
            }
        }

        public void CanvasResize()
        {
            var previousImage = imageLocationAndSize;
            SetImageLocationAndSize();
            if (!IsVisible(imageLocationAndSize) && IsVisible(previousImage))
            {
                // The canvas has no area (for example the window is minimized): keep the last usable layout.
                imageLocationAndSize = view.PCanvas.BackgroundImage == null ? null : previousImage;
                return;
            }

            PlaceObjects(previousImage);
        }

        /// <summary>
        /// Moves the objects to their place on the image as it is shown now.
        /// The place of an object that was added, moved or resized since the last call is read from <paramref name="previousImage"/>, the image it was put on.
        /// </summary>
        private void PlaceObjects(Mtf.Controls.Models.LocationAndSize previousImage)
        {
            if (!IsVisible(previousImage) || !IsVisible(imageLocationAndSize))
            {
                return;
            }

            foreach (Control control in view.PCanvas.Controls)
            {
                if (!placements.TryGetValue(control, out var placement) || control.Bounds != placement.ShownBounds)
                {
                    placement = new MapObjectPlacement
                    {
                        BoundsOnImage = new Rectangle(control.Left - previousImage.Left, control.Top - previousImage.Top, control.Width, control.Height),
                        ImageSize = previousImage.Size
                    };
                    placements[control] = placement;
                }

                var scaleX = (double)imageLocationAndSize.Width / placement.ImageSize.Width;
                var scaleY = (double)imageLocationAndSize.Height / placement.ImageSize.Height;
                control.Bounds = new Rectangle(
                    (int)Math.Round((scaleX * placement.BoundsOnImage.X) + imageLocationAndSize.Left),
                    (int)Math.Round((scaleY * placement.BoundsOnImage.Y) + imageLocationAndSize.Top),
                    (int)Math.Round(scaleX * placement.BoundsOnImage.Width),
                    (int)Math.Round(scaleY * placement.BoundsOnImage.Height));
                placement.ShownBounds = control.Bounds;
            }
        }

        private static bool IsVisible(Mtf.Controls.Models.LocationAndSize image)
        {
            return image != null && image.Width > 0 && image.Height > 0;
        }

        /// <summary>The place of an object on the map image, measured on an image of <see cref="ImageSize"/>, so that repeated resizing does not add up rounding errors.</summary>
        private sealed class MapObjectPlacement
        {
            public Rectangle BoundsOnImage { get; set; }

            public Size ImageSize { get; set; }

            /// <summary>The bounds set by the last placement. Different bounds mean that the user has moved or resized the object.</summary>
            public Rectangle ShownBounds { get; set; }
        }
    }
}
