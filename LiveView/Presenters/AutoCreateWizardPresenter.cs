using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Extensions;
using LiveView.Forms;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using LiveView.Services;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService;
using Mtf.Permissions.Enums;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class AutoCreateWizardPresenter : BasePresenter
    {
        private const int CameraIndex = 0;
        private const string GridHasBeenCreated = "Grid '{0}' has been created.";
        private const string SequenceHasBeenCreated = "Sequence '{0}' has been created.";

        private IAutoCreateWizardView view;
        private readonly ICameraRepository cameraRepository;
        private readonly ISequenceRepository sequenceRepository;
        private readonly IGridRepository gridRepository;
        private readonly ISequenceGridsRepository sequenceGridsRepository;
        private readonly IGridCameraRepository gridCameraRepository;
        private readonly IVideoSourceRepository videoSourceRepository;
        private readonly ILogger<AutoCreateWizard> logger;

        public AutoCreateWizardPresenter(AutoCreateWizardPresenterDependencies dependencies)
            : base(dependencies)
        {
            sequenceRepository = dependencies.SequenceRepository;
            gridRepository = dependencies.GridRepository;
            sequenceGridsRepository = dependencies.SequenceGridsRepository;
            cameraRepository = dependencies.CameraRepository;
            gridCameraRepository = dependencies.GridCameraRepository;
            videoSourceRepository = dependencies.VideoSourceRepository;
            logger = dependencies.Logger;
        }

        public new void SetView(IView view)
        {
            base.SetView(view);
            this.view = view as IAutoCreateWizardView;
        }

        public void AddAll()
        {
            AddToRightSide(view.GetItems(view.LeftSide).Cast<ListViewItem>());
        }

        /// <summary>Adds the cameras and the video sources that are not there yet.</summary>
        private void AddToRightSide(IEnumerable<ListViewItem> items)
        {
            var itemsToView = new List<ListViewItem>();
            foreach (var item in items)
            {
                if (!view.HasItemWithTag(view.RightSide, item.Tag))
                {
                    AddClonedItem(itemsToView, item);
                }
            }
            view.AddToItems(view.RightSide, itemsToView.ToArray());
            AfterItemCountChange();
        }

        private static void AddClonedItem(List<ListViewItem> itemsToView, ListViewItem item)
        {
            itemsToView.Add((ListViewItem)item.Clone());
        }

        public void AfterItemCountChange()
        {
            GetDividers();
            SetTickState();
        }

        public void AddSelected()
        {
            AddToRightSide(view.GetSelectedItems(view.LeftSide).Cast<ListViewItem>());
        }

        private void SetTickState()
        {
            var isCompatible = IsCameraNumbnerCompatibleWithGrid();
            view.PbCheck.Image = isCompatible ? view.ImageList.Images[1] : view.ImageList.Images[2];
        }

        private bool IsCameraNumbnerCompatibleWithGrid()
        {
            var cameraCountInGrid = GetCameraCountInSelectedGrid();
            var cameraCount = view.RightSide.Items.Count;
            return cameraCountInGrid > 0 && cameraCount > 0 && cameraCount % cameraCountInGrid == 0;
        }

        private int GetCameraCountInSelectedGrid()
        {
            return view.CbGrids.SelectedItem is Grid grid ? gridCameraRepository.SelectWhere(new { GridId = grid.Id }).Count : 0; // ToDo: Select count script
        }

        /// <summary>A sequence can be created from every x-th grid: the dividers of the number of the grids.</summary>
        private void GetDividers()
        {
            var cameraCountInGrid = GetCameraCountInSelectedGrid();
            var gridCount = cameraCountInGrid > 0 ? view.RightSide.Items.Count / cameraCountInGrid : 0;
            view.CbX.Items.Clear();
            view.CbX.Items.Add("1");

            for (int i = 2; i <= gridCount; i++)
            {
                if (gridCount % i == 0)
                {
                    view.CbX.Items.Add(i.ToString());
                }
            }

            view.CbX.SelectedIndex = 0;
        }

        public void AutoCreate()
        {
            if (!IsCameraNumbnerCompatibleWithGrid())
            {
                ShowError("Try to change the grid or the number of cameras in the right side list.");
                return;
            }

            // The cells are collected first: nothing is created when one of them cannot be.
            if (!TryGetCells(out var cells))
            {
                return;
            }

            var templateGrid = (Grid)view.CbGrids.SelectedItem;
            var templateGridCameras = gridCameraRepository.SelectWhere(new { GridId = templateGrid.Id });
            var grids = Split(cells, templateGridCameras.Count).Select(cellsOfGrid => CreateGrid(templateGrid, templateGridCameras, cellsOfGrid)).ToList();
            if (view.ChkCreateSequences.Checked)
            {
                foreach (var gridsOfSequence in Split(grids, Math.Max(1, Parser.ToInt32(view.CbX.Text))))
                {
                    CreateSequence(gridsOfSequence);
                }
            }
        }

        /// <summary>The names and what they show: a camera, or a video source of an agent.</summary>
        private bool TryGetCells(out List<KeyValuePair<string, GridCamera>> cells)
        {
            cells = new List<KeyValuePair<string, GridCamera>>();
            foreach (ListViewItem item in view.RightSide.Items)
            {
                if (item.Tag is Camera camera)
                {
                    cells.Add(new KeyValuePair<string, GridCamera>(camera.CameraName, new GridCamera { CameraId = camera.Id, CameraMode = camera.FullscreenMode }));
                }
                else if (item.Tag is VideoSourceDto videoSource)
                {
                    var videoSourceId = VideoSourceFinder.GetId(videoSource, videoSourceRepository);
                    if (videoSourceId == null)
                    {
                        ShowError($"{Lng.Elem("The grid cannot be saved, this video source of the agent is not in the database:")} {videoSource}");
                        return false;
                    }

                    cells.Add(new KeyValuePair<string, GridCamera>(videoSource.Name, new GridCamera { VideoSourceId = videoSourceId, CameraMode = CameraMode.VideoSource }));
                }
            }

            return true;
        }

        private static List<List<TItem>> Split<TItem>(List<TItem> items, int count)
        {
            return items.Select((item, index) => new { item, index }).GroupBy(x => x.index / count, x => x.item).Select(group => group.ToList()).ToList();
        }

        private void CreateSequence(List<Grid> grids)
        {
            var sequence = new Database.Models.Sequence
            {
                Name = $"{view.TbSequenceNamePrefix.Text}{GetName(grids.Select(grid => grid.Name).ToList())}{view.TbSequenceNamePostfix.Text}",
                Active = true
            };
            var sequenceId = sequenceRepository.InsertAndReturnId<int>(sequence);

            int number = 1;
            foreach (var grid in grids)
            {
                sequenceGridsRepository.Insert(new SequenceGrid
                {
                    SequenceId = sequenceId,
                    GridId = grid.Id,
                    Number = number++,
                    TimeToShow = (int)view.NudSecondsToShow.Value
                });
            }
            logger.LogInfo(SequenceManagementPermissions.Create, SequenceHasBeenCreated, sequence.Name);
            Globals.OnSequencesOrTemplatesChanged();
        }

        private Grid CreateGrid(Grid templateGrid, ReadOnlyCollection<GridCamera> templateGridCameras, List<KeyValuePair<string, GridCamera>> cells)
        {
            var grid = new Grid
            {
                Name = $"{view.TbGridNamePrefix.Text}{GetName(cells.Select(cell => cell.Key).ToList())}{view.TbGridNamePostfix.Text}",
                Columns = templateGrid.Columns,
                Rows = templateGrid.Rows,
                PixelsFromBottom = templateGrid.PixelsFromBottom,
                PixelsFromRight = templateGrid.PixelsFromRight,
                Priority = templateGrid.Priority
            };
            grid.Id = gridRepository.InsertAndReturnId<int>(grid);
            logger.LogInfo(GridManagementPermissions.Create, GridHasBeenCreated, grid.Name);

            for (var i = 0; i < cells.Count; i++)
            {
                var templateCamera = templateGridCameras[i];
                var cell = cells[i].Value;
                gridCameraRepository.Insert(new GridCamera
                {
                    GridId = grid.Id,
                    CameraId = cell.CameraId,
                    VideoSourceId = cell.VideoSourceId,
                    CameraMode = cell.CameraMode,
                    InitRow = templateCamera.InitRow,
                    InitCol = templateCamera.InitCol,
                    EndRow = templateCamera.EndRow,
                    EndCol = templateCamera.EndCol,
                    Left = templateCamera.Left,
                    Width = templateCamera.Width,
                    Top = templateCamera.Top,
                    Height = templateCamera.Height,
                    CsrNumberOfPhotos = templateCamera.CsrNumberOfPhotos,
                    CsrSaveImages = templateCamera.CsrSaveImages,
                    CsrValue = templateCamera.CsrValue,
                    Frame = templateCamera.Frame,
                    MotionNumberOfPhotos = templateCamera.MotionNumberOfPhotos,
                    MotionSaveImages = templateCamera.MotionSaveImages,
                    MotionValue = templateCamera.MotionValue,
                    Osd = templateCamera.Osd,
                    Ptz = templateCamera.Ptz,
                    ShowDateTime = templateCamera.ShowDateTime
                });
            }

            return grid;
        }

        private static string GetName(List<string> names)
        {
            return names.Count > 1 ? $"{names.First()} - {names.Last()}" : names.First();
        }

        public void RemoveAll()
        {
            view.RemoveAllItem(view.RightSide);
            AfterItemCountChange();
        }

        public void RemoveSelected()
        {
            view.RemoveSelectedItems(view.RightSide);
            AfterItemCountChange();
        }

        public override void Load()
        {
            CameraListProvider.AddCameras(view.LeftSide, cameraRepository.SelectAll(), CameraIndex);

            var grids = gridRepository.SelectAll();
            view.AddItems(view.CbGrids, grids);
            view.SelectByIndex(view.CbGrids);
        }
    }
}
