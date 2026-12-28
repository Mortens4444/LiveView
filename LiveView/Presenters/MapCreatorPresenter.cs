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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class MapCreatorPresenter : BasePresenter
    {
        private const string MapHasBeenCreated = "Map '{0}' has been created.";
        private const string MapHasBeenUpdated = "Map '{0}' has been updated.";
        private const string MapHasBeenDeleted = "Map '{0}' has been deleted.";

        /// <summary>LiveView is a 32-bit program, and the whole model is in its memory.</summary>
        private const int MaxModelSizeInMegabytes = 100;

        private readonly IAgentRepository agentRepository;
        private readonly IVideoServerRepository videoServerRepository;
        private readonly ICameraRepository cameraRepository;
        private readonly ICameraFunctionRepository cameraFunctionRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly IGridCameraRepository gridCameraRepository;
        private readonly IMapRepository mapRepository;
        private readonly IActionObjectRepository actionObjectRepository;
        private readonly IMapActionObjectRepository mapActionObjectRepository;
        private readonly MapObjectPictures mapObjectPictures;
        private readonly ILogger<MapCreator> logger;
        private readonly PermissionManager<User> permissionManager;
        private readonly ReadOnlyCollection<GridCamera> gridCameras;
        private readonly Dictionary<Control, MapObjectPlacement> placements = new Dictionary<Control, MapObjectPlacement>();
        private readonly List<int> deletedObjectIds = new List<int>();

        /// <summary>The objects of the 3D model (<see cref="IMapCreatorView.PModelObjects"/>) and their places on it.</summary>
        private readonly Dictionary<Control, Map3DPoint> modelPositions = new Dictionary<Control, Map3DPoint>();

        /// <summary>The objects that show the picture of their camera; the value is null when it cannot be shown.</summary>
        private readonly Dictionary<Control, CameraPictureSource> cameraPictures = new Dictionary<Control, CameraPictureSource>();

        /// <summary>The same pictures on the objects of the picture of the map.</summary>
        private readonly Dictionary<Control, CameraPicturePainter> painters = new Dictionary<Control, CameraPicturePainter>();
        private Mtf.Controls.Models.LocationAndSize imageLocationAndSize;
        private IMapCreatorView view;
        private Map loadedMap;
        private Image image;

        /// <summary>The 3D model of the map (glb), null when it has none.</summary>
        private byte[] model;
        private bool modelChanged;
        private int lastModelObjectKey;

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
            mapObjectPictures = dependencies.MapObjectPictures;
            logger = dependencies.Logger;
            permissionManager = dependencies.PermissionManager;

            gridCameras = gridCameraRepository.SelectAll();
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IMapCreatorView;
            this.view.Map3DView.PointPicked += (sender, position) => AddModelObject(position);
            this.view.Map3DView.ObjectMenuRequested += Map3DView_ObjectMenuRequested;
            this.view.Map3DView.ObjectChanged += Map3DView_ObjectChanged;
        }

        private bool ShowsModel => MapDto.ShowsModelOf((MapViewMode)Math.Max(0, view.CbViewMode.SelectedIndex), model != null, view.PCanvas.BackgroundImage != null);

        public void AddObject(DragEventArgs e = null)
        {
            if (ShowsModel)
            {
                // The view answers with the point of the model, see AddModelObject.
                view.Map3DView.PickPoint(e == null ? (Point?)null : view.PCanvas.PointToClient(new Point(e.X, e.Y)));
                return;
            }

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

        private void AddModelObject(Map3DPoint position)
        {
            var panel = view.PTemplate.Clone(Point.Empty);
            panel.ContextMenuStrip = view.CmsObjectMenu;
            AddModelObject(panel, position);
            ShowModelObjects();
        }

        private void AddModelObject(MovableSizablePanel panel, Map3DPoint position)
        {
            // The view knows the object by it: a new object has no id yet.
            panel.AccessibleName = (++lastModelObjectKey).ToString(CultureInfo.InvariantCulture);
            view.PModelObjects.Controls.Add(panel);
            modelPositions[panel] = position;
        }

        private Control GetModelObject(string key)
        {
            return modelPositions.Keys.FirstOrDefault(control => control.AccessibleName == key);
        }

        private void Map3DView_ObjectChanged(object sender, (string Id, Map3DPoint Position, Size Size) e)
        {
            var mapObject = GetModelObject(e.Id);
            if (mapObject != null)
            {
                mapObject.Size = e.Size;
                modelPositions[mapObject] = e.Position;
                ShowModelObjects();
            }
        }

        /// <summary>The menu belongs to the hidden object, put where the view shows it: so the menu works in the same way as on the picture of the map.</summary>
        private void Map3DView_ObjectMenuRequested(object sender, (string Id, Point Location) e)
        {
            var mapObject = GetModelObject(e.Id);
            if (mapObject != null)
            {
                mapObject.Location = e.Location;
                view.CmsObjectMenu.Show(mapObject, Point.Empty);
            }
        }

        private void ShowModelObjects()
        {
            view.Map3DView.ShowObjects(modelPositions.Select(item => new Map3DObject
            {
                Id = item.Key.AccessibleName,
                Position = item.Value,
                Width = item.Key.Width,
                Height = item.Key.Height,
                Comment = item.Key.Text,
                Image = GetImage(item.Key),
                Picture = cameraPictures.TryGetValue(item.Key, out var picture) ? picture : null
            }).ToList());
        }

        /// <summary>The picture or the 3D model, as it is selected: the map will show the same.</summary>
        public void ShowSelectedView()
        {
            view.Map3DView.Visible = ShowsModel;
        }

        public void PrepareObjectMenu()
        {
            var mapObject = view.CmsObjectMenu.SourceControl;
            view.TsmiShowPicture.Enabled = mapObject != null && MapObjectPictures.HasCamera(GetAction(mapObject).ActionType);
            view.TsmiShowPicture.Checked = mapObject != null && cameraPictures.ContainsKey(mapObject);
        }

        public void ToggleCameraPicture()
        {
            var mapObject = view.CmsObjectMenu.SourceControl;
            if (mapObject == null)
            {
                return;
            }

            if (cameraPictures.ContainsKey(mapObject))
            {
                HideCameraPicture(mapObject);
            }
            else if (!ShowCameraPicture(mapObject))
            {
                ShowInfo("The picture of this camera cannot be shown on a map (its mode has no picture here, or you have no permission to view it).");
            }
            ShowModelObjects();
        }

        /// <returns>False when the picture cannot be shown now. It is saved nevertheless: other users may view the camera.</returns>
        private bool ShowCameraPicture(Control mapObject)
        {
            HideCameraPicture(mapObject);
            var action = GetAction(mapObject);
            var picture = mapObjectPictures.Open(action.ActionType, action.ActionReferencedId);
            cameraPictures[mapObject] = picture;
            if (picture != null && !modelPositions.ContainsKey(mapObject))
            {
                painters[mapObject] = new CameraPicturePainter(mapObject, picture);
            }

            return picture != null;
        }

        private void HideCameraPicture(Control mapObject)
        {
            if (painters.Remove(mapObject, out var painter))
            {
                painter.Dispose();
            }
            if (cameraPictures.Remove(mapObject, out var picture))
            {
                picture?.Dispose();
            }
        }

        /// <summary>Closes the streams of the cameras.</summary>
        public void CloseCameraPictures()
        {
            foreach (var mapObject in cameraPictures.Keys.ToList())
            {
                HideCameraPicture(mapObject);
            }
        }

        /// <summary>The object has got another camera or map.</summary>
        private void SetFunctionality(MovableSizablePanel mapObject, object functionality)
        {
            mapObject.Tag = functionality;
            if (cameraPictures.ContainsKey(mapObject))
            {
                if (MapObjectPictures.HasCamera(GetAction(mapObject).ActionType))
                {
                    ShowCameraPicture(mapObject);
                }
                else
                {
                    HideCameraPicture(mapObject);
                }
                ShowModelObjects();
            }
        }

        public override void Load()
        {
            var maps = mapRepository.SelectAll();
            if (view.CbViewMode.SelectedIndex < 0)
            {
                view.CbViewMode.SelectedIndex = (int)MapViewMode.Automatic;
            }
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
                    SetFunctionality(movableSizablePanel, menuItem.Tag);
                }
            }
            else if (sender is ToolStripMenuItem mapMenuItem && mapMenuItem.Tag is Map)
            {
                var dropDownMenu = mapMenuItem.GetCurrentParent() as ToolStripDropDownMenu;
                var contextMenu = dropDownMenu?.OwnerItem?.OwnerItem?.Owner as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is MovableSizablePanel movableSizablePanel)
                {
                    SetFunctionality(movableSizablePanel, mapMenuItem.Tag);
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
            SetModel(map.HasModel ? mapRepository.SelectModel(map.Id) : null, false);
            view.CbViewMode.SelectedIndex = (int)map.ViewMode;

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
                if (MapObjectDto.GetPosition(mapObject) is Map3DPoint position)
                {
                    AddModelObject(panel, position);
                    if (mapObject.ShowPicture)
                    {
                        ShowCameraPicture(panel);
                    }
                    continue;
                }

                view.PCanvas.Controls.Add(panel);
                if (mapObject.ShowPicture)
                {
                    ShowCameraPicture(panel);
                }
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
            ShowModelObjects();
            ShowSelectedView();
        }

        private void ClearObjects()
        {
            ClearPictureObjects();
            ClearModelObjects();
        }

        private void ClearPictureObjects()
        {
            ClearObjects(view.PCanvas);
            placements.Clear();
        }

        private void ClearModelObjects()
        {
            ClearObjects(view.PModelObjects);
            modelPositions.Clear();
            ShowModelObjects();
        }

        private void ClearObjects(Panel panel)
        {
            foreach (Control control in panel.Controls)
            {
                HideCameraPicture(control);
            }
            panel.Controls.Clear();
        }

        private void SetModel(byte[] model, bool changed)
        {
            this.model = model;
            modelChanged = changed;
            view.Map3DView.ShowModel(model, true);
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
                LoadMapFile(view.OpenFileDialog.FileName);
            }
        }

        /// <summary>A glb file becomes the 3D model of the map, an image its picture. A map may have both, with their own objects.</summary>
        public void LoadMapFile(string fileName)
        {
            if (GlbFile.HasExtension(fileName))
            {
                LoadMapModel(fileName);
                return;
            }

            image = Image.FromFile(fileName);
            view.PCanvas.BackgroundImage = image;

            // The objects of the previous image are deleted from the database too when the map is saved.
            foreach (Control control in view.PCanvas.Controls)
            {
                MarkAsDeleted(control);
            }
            ClearPictureObjects();
            ShowLoadedView(MapViewMode.Picture);
        }

        private void LoadMapModel(string fileName)
        {
            var content = GlbFile.Read(fileName, MaxModelSizeInMegabytes, out var error);
            if (content == null)
            {
                ShowError(error);
                return;
            }

            foreach (Control control in view.PModelObjects.Controls)
            {
                MarkAsDeleted(control);
            }
            ClearModelObjects();
            SetModel(content, true);
            ShowLoadedView(MapViewMode.Model);
        }

        /// <summary>What was loaded is seen at once: when the selected view would hide it, the selection is changed.</summary>
        private void ShowLoadedView(MapViewMode loaded)
        {
            if (ShowsModel != (loaded == MapViewMode.Model))
            {
                view.CbViewMode.SelectedIndex = (int)loaded;
            }
            ShowSelectedView();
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
            SetModel(null, false);
            view.CbViewMode.SelectedIndex = (int)MapViewMode.Automatic;
            ShowSelectedView();
        }

        public bool SaveMap()
        {
            if (imageLocationAndSize == null && model == null)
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

            if (modelChanged || (existingMap == null && model != null))
            {
                // It may be large: it is not written again when only the objects have changed.
                mapRepository.UpdateModel(mapId, model);
                modelChanged = false;
            }

            foreach (var control in view.PCanvas.Controls.Cast<Control>().Concat(view.PModelObjects.Controls.Cast<Control>()))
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
            var mapObject = GetAction(control);
            mapObject.Comment = control.Text;
            mapObject.Width = control.Size.Width;
            mapObject.Height = control.Size.Height;
            mapObject.Image = GetImage(control);
            mapObject.ShowPicture = cameraPictures.ContainsKey(control);
            if (modelPositions.TryGetValue(control, out var position))
            {
                mapObject.PositionX = position.X;
                mapObject.PositionY = position.Y;
                mapObject.PositionZ = position.Z;
            }
            else
            {
                mapObject.X = control.Location.X - imageLocationAndSize.Left;
                mapObject.Y = control.Location.Y - imageLocationAndSize.Top;
            }

            return mapObject;
        }

        private static byte[] GetImage(Control control)
        {
            try
            {
                return Services.ImageConverter.ImageToByteArray(control.BackgroundImage);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>What the object does when it is clicked.</summary>
        private ActionObject GetAction(Control control)
        {
            var mapObject = new ActionObject();
            if (control.Tag is Camera camera)
            {
                mapObject.ActionType = MapActionType.OpenCamera;
                mapObject.ActionReferencedId = camera.Id;
            }
            else if (control.Tag is VideoSourceDto videoSource)
            {
                mapObject.ActionType = MapActionType.OpenVideoSource;
                var videoSourceInfo = videoSourceRepository.SelectVideoSourceAndAgentInfoByName(videoSource.Agent.ServerIp, videoSource.Name);
                mapObject.ActionReferencedId = videoSourceInfo?.Item2?.Id ?? 0;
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
                OriginalHeight = imageLocationAndSize?.Height ?? 0,
                OriginalWidth = imageLocationAndSize?.Width ?? 0,
                ViewMode = (MapViewMode)Math.Max(0, view.CbViewMode.SelectedIndex)
            };
        }

        public static void SetDragEffect(DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(typeof(MovableSizablePanel)) ? DragDropEffects.Move : DragDropEffects.None;
        }

        public void AddCommentToPanel(object sender)
        {
            if (sender is ToolStripTextBox menuTextBox)
            {
                var dropDownMenu = menuTextBox.GetCurrentParent() as ToolStripDropDownMenu;
                var contextMenu = dropDownMenu?.OwnerItem?.Owner as ContextMenuStrip;
                var sourceControl = contextMenu?.SourceControl;

                if (sourceControl is MovableSizablePanel movableSizablePanel)
                {
                    movableSizablePanel.Text = menuTextBox.Text;
                    ShowModelObjects();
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
                    HideCameraPicture(movableSizablePanel);
                    placements.Remove(movableSizablePanel);
                    modelPositions.Remove(movableSizablePanel);
                    movableSizablePanel.Parent.Controls.Remove(movableSizablePanel);
                    ShowModelObjects();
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
                    ShowModelObjects();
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
                    ShowModelObjects();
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
                        ShowModelObjects();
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
