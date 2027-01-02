using Database.Models;
using LiveView.Core.CustomEventArgs;
using LiveView.Core.Dto;
using LiveView.Core.Extensions;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Enums;
using LiveView.Interfaces;
using LiveView.Presenters;
using LiveView.Services;
using LiveView.Services.Coloring;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mtf.LanguageService.Windows.Forms;
using Mtf.MessageBoxes;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Linq;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class ControlCenter : BaseDisplayView, IControlCenterView
    {
        /// <summary>Opened when the form is initialized (shown), then cleared so it is not opened again.</summary>
        private Camera camera;
        private readonly ILogger<ControlCenter> logger;

        private const int SmallestSectionHeight = 40;

        /// <summary>The state of the panel; its Visible property is false in a hidden window too.</summary>
        private bool isActiveSequenceShown = true;

        private ControlCenterPresenter presenter;

        public Label LblSequenceName => lblSequenceName;

        public Label LblNumberOfCameras => lblNumberOfCameras;

        public Label LblGridName => lblGridName;

        public Label LblGridNumber => lblGridNumber;

        public Label LblSecondsLeft => lblSecondsLeft;

        private void RemoteDisplays_Changed(object sender, ListChangedEventArgs<DisplayDto> e)
        {
            CachedDisplays = null;
        }

        public ControlCenter(IServiceProvider serviceProvider) : base(serviceProvider, typeof(ControlCenterPresenter))
        {
            InitializeComponent();
            canBeClosedAlways = true;
            ShowActiveSequence(false);
            foreach (var list in new[] { lvSequences, lvCameras, lvTemplates })
            {
                // Each has one column, with the names.
                list.ClientSizeChanged += (sender, e) => list.Columns[0].Width = list.ClientSize.Width;
                list.Columns[0].Width = list.ClientSize.Width;
            }

            if (DarkMode.IsOn)
            {
                // It is black.
                pbCrossHair.BackColor = Color.Silver;
            }
            logger = serviceProvider.GetRequiredService<ILogger<ControlCenter>>();
            if (Database.Services.DatabaseInitializer.IsInMemoryStorage)
            {
                InMemoryModeBanner.Attach(this);
            }

            permissionManager.ApplyPermissionsOnControls(this);

            Translator.Translate(this);

            DisplayManager.RemoteDisplays.Changed += RemoteDisplays_Changed;
            Disposed += (sender, e) => DisplayManager.RemoteDisplays.Changed -= RemoteDisplays_Changed;
        }

        public void SetImagesEnabledState()
        {
            var panTilt = permissionManager.HasPermission(CameraManagementPermissions.PanTilt) == AccessResult.Allowed;
            if (!panTilt)
            {
                btnMoveCameraNorthWest.Image = Properties.Resources.nw_g;
                btnMoveCameraNorthEast.Image = Properties.Resources.ne_g;
                btnMoveCameraSouthWest.Image = Properties.Resources.sw_g;
                btnMoveCameraSouthEast.Image = Properties.Resources.se_g;
                btnMoveCameraToPresetZero.Image = Properties.Resources.house_g;
            }
            else
            {
                btnMoveCameraNorthWest.Image = Properties.Resources.nw;
                btnMoveCameraNorthEast.Image = Properties.Resources.ne;
                btnMoveCameraSouthWest.Image = Properties.Resources.sw;
                btnMoveCameraSouthEast.Image = Properties.Resources.se;
                btnMoveCameraToPresetZero.Image = Properties.Resources.house;
            }
            btnMoveCameraNorthWest.Enabled = panTilt;
            btnMoveCameraNorthEast.Enabled = panTilt;
            btnMoveCameraSouthWest.Enabled = panTilt;
            btnMoveCameraSouthEast.Enabled = panTilt;
            btnMoveCameraToPresetZero.Enabled = panTilt;

            btnCloseSequenceApplications.Enabled = permissionManager.HasPermission(SequenceManagementPermissions.Close) == AccessResult.Allowed;
            btnCloseFullScreenCamera.Enabled = permissionManager.HasPermission(CameraManagementPermissions.CloseFullScreen) == AccessResult.Allowed;

            var pan = permissionManager.HasPermission(CameraManagementPermissions.Pan) == AccessResult.Allowed;
            if (!pan)
            {
                btnMoveCameraEast.Image = Properties.Resources.e_g;
                btnMoveCameraWest.Image = Properties.Resources.w_g;
            }
            else
            {
                btnMoveCameraEast.Image = Properties.Resources.arrow_right;
                btnMoveCameraWest.Image = Properties.Resources.arrow_left;
            }
            btnMoveCameraEast.Enabled = pan;
            btnMoveCameraWest.Enabled = pan;

            var tilt = permissionManager.HasPermission(CameraManagementPermissions.Tilt) == AccessResult.Allowed;
            if (!tilt)
            {
                btnMoveCameraNorth.Image = Properties.Resources.n_g;
                btnMoveCameraSouth.Image = Properties.Resources.s_g;
            }
            else
            {
                btnMoveCameraNorth.Image = Properties.Resources.arrow_up;
                btnMoveCameraSouth.Image = Properties.Resources.arrow_down;
            }
            btnMoveCameraNorth.Enabled = tilt;
            btnMoveCameraSouth.Enabled = tilt;
        }

        public Point HomeLocation
        {
            get
            {
                if ((Location.X != -32000) && (Location.Y != -32000))
                {
                    return new Point(Location.X + pCrossHair.Location.X + pbCrossHair.Width / 2 + 5, Location.Y + pDisplays.Location.Y + pCrossHair.Location.Y + SystemInformation.CaptionHeight + pbCrossHair.Height / 2 + 3);
                }

                return new Point(Screen.PrimaryScreen.Bounds.Width / 2, Screen.PrimaryScreen.Bounds.Height / 2);
            }
        }

        public Panel PDisplayDevices => pDisplayDevices;

        public ListView LvCameras => lvCameras;

        public ListView LvSequences => lvSequences;

        public ListView LvTemplates => lvTemplates;

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string SectionHeights
        {
            get => String.Join(";", ResizableSections.Select(section => section.Height));
            set
            {
                var heights = (value ?? String.Empty).Split(';');
                var sections = ResizableSections;
                for (var i = 0; i < Math.Min(heights.Length, sections.Length); i++)
                {
                    if (Int32.TryParse(heights[i], out var height) && height >= SmallestSectionHeight && height < ClientSize.Height / 2)
                    {
                        sections[i].Height = height;
                    }
                }
            }
        }

        private Panel[] ResizableSections => new[] { pSequences, pDisplays, pTemplates };

        public void ShowLists(bool hasSequences, bool hasTemplates)
        {
            pSequences.Visible = hasSequences;
            spitter1.Visible = hasSequences;
            pTemplates.Visible = hasTemplates;
            splitter4.Visible = hasTemplates;
            pMain.PerformLayout();
        }

        public void ShowActiveSequence(bool isShown)
        {
            if (isShown != isActiveSequenceShown)
            {
                isActiveSequenceShown = isShown;
                pActiveSequence.Visible = isShown;
                pMain.PerformLayout();
            }
        }

        private void Splitter_SplitterMoved(object sender, SplitterEventArgs e)
        {
            presenter?.SaveSectionHeights();
        }

        private void ControlCenter_Shown(object sender, EventArgs e)
        {
            Initialize();
            presenter.SaveIsOpen(true);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (e.CloseReason == CloseReason.UserClosing)
            {
                presenter?.SaveIsOpen(false);
            }
        }

        public void Initialize()
        {
            presenter = Presenter as ControlCenterPresenter;
            presenter.Load();
            presenter.StartCameraApp(camera);
            camera = null;
        }

        [RequirePermission(SequenceManagementPermissions.Close)]
        private void BtnCloseSequenceApplications_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            ControlCenterPresenter.CloseSequenceApplications();
        }

        [RequirePermission(CameraManagementPermissions.CloseFullScreen)]
        private void BtnCloseFullScreenCamera_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            ControlCenterPresenter.CloseFullScreenCameraApplication();
        }

        [RequirePermission(DisplayManagementPermissions.Select)]
        private void BtnIdentify_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.IdentifyDisplays();
        }

        [RequirePermission(GridManagementPermissions.Navigate)]
        private void BtnShowPreviousGrid_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowPreviousGrid();
        }

        [RequirePermission(GridManagementPermissions.Navigate)]
        private void BtnPlayOrPauseSequence_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.PlayOrPauseSequence();
        }

        [RequirePermission(GridManagementPermissions.Navigate)]
        private void BtnShowNextGrid_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ShowNextGrid();
        }

        [RequirePermission(GridManagementPermissions.Rearrange)]
        private void BtnRearrangeGrid_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.RearrangeGrids();
        }

        [RequirePermission(CameraManagementPermissions.ZoomIn)]
        private void BtnZoomIn_MouseDown(object sender, MouseEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ZoomIn();
        }

        private void BtnZoomIn_MouseUp(object sender, MouseEventArgs e)
        {
            presenter.StopZoom();
        }

        [RequirePermission(CameraManagementPermissions.ZoomOut)]
        private void BtnZoomOut_MouseDown(object sender, MouseEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ZoomOut();
        }

        private void BtnZoomOut_MouseUp(object sender, MouseEventArgs e)
        {
            presenter.StopZoom();
        }

        [RequirePermission(CameraManagementPermissions.PanTilt)]
        private void BtnMoveCameraNorthWest_MouseDown(object sender, MouseEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveToNorthWest();
        }

        private void BtnMoveCameraNorthWest_MouseUp(object sender, MouseEventArgs e)
        {
            presenter.StopMoving();
        }

        [RequirePermission(CameraManagementPermissions.Tilt)]
        private void BtnMoveCameraNorth_MouseDown(object sender, MouseEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveToNorth();
        }

        private void BtnMoveCameraNorth_MouseUp(object sender, MouseEventArgs e)
        {
            presenter.StopMoving();
        }

        [RequirePermission(CameraManagementPermissions.PanTilt)]
        private void BtnMoveCameraNorthEast_MouseDown(object sender, MouseEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveToNorthEast();
        }

        private void BtnMoveCameraNorthEast_MouseUp(object sender, MouseEventArgs e)
        {
            presenter.StopMoving();
        }

        [RequirePermission(CameraManagementPermissions.Pan)]
        private void BtnMoveCameraWest_MouseDown(object sender, MouseEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveToWest();
        }

        private void BtnMoveCameraWest_MouseUp(object sender, MouseEventArgs e)
        {
            presenter.StopMoving();
        }

        [RequirePermission(CameraManagementPermissions.Preset)]
        private void BtnMoveCameraToPresetZero_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveToPresetZero();
        }

        [RequirePermission(CameraManagementPermissions.Pan)]
        private void BtnMoveCameraEast_MouseDown(object sender, MouseEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveToEast();
        }

        private void BtnMoveCameraEast_MouseUp(object sender, MouseEventArgs e)
        {
            presenter.StopMoving();
        }

        [RequirePermission(CameraManagementPermissions.PanTilt)]
        private void BtnMoveCameraSouthWest_MouseDown(object sender, MouseEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveToSouthWest();
        }

        private void BtnMoveCameraSouthWest_MouseUp(object sender, MouseEventArgs e)
        {
            presenter.StopMoving();
        }

        [RequirePermission(CameraManagementPermissions.Tilt)]
        private void BtnMoveCameraSouth_MouseDown(object sender, MouseEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveToSouth();
        }

        private void BtnMoveCameraSouth_MouseUp(object sender, MouseEventArgs e)
        {
            presenter.StopMoving();
        }

        [RequirePermission(CameraManagementPermissions.PanTilt)]
        private void BtnMoveCameraSouthEast_MouseDown(object sender, MouseEventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveToSouthEast();
        }

        private void BtnMoveCameraSouthEast_MouseUp(object sender, MouseEventArgs e)
        {
            presenter.StopMoving();
        }

        private void PDisplayDevices_Paint(object sender, PaintEventArgs e)
        {
            try
            {
                if (CachedDisplays == null)
                {
                    GetAndCacheDisplays(PDisplayDevices.Size);
                }

                DrawDisplays(PDisplayDevices, e.Graphics, DisplayDrawingTools.Selected, true);
                DrawMouse(e.Graphics, PDisplayDevices.Size);
            }
            catch (Exception ex)
            {
                logger.LogException(ex);
                DebugErrorBox.Show(ex);
            }
        }

        private void LvSequences_ItemSelectionChanged(object sender, ListViewItemSelectionChangedEventArgs e)
        {
            if (e.IsSelected && e.Item.Tag is Database.Models.Sequence sequence)
            {
                if (presenter.StartSequenceApp(sequence))
                {
                    Thread.Sleep(1000);
                    e.Item.Selected = false;
                }
            }
        }

        private void LvCameras_ItemSelectionChanged(object sender, ListViewItemSelectionChangedEventArgs e)
        {
            if (e.IsSelected && e.Item.Tag is Camera camera)
            {
                if (presenter.StartCameraApp(camera))
                {
                    Thread.Sleep(1000);
                    e.Item.Selected = false;
                }
            }
            else if (e.IsSelected && e.Item.Tag is VideoSourceDto videoSource)
            {
                if (presenter.StartCameraApp(videoSource))
                {
                    Thread.Sleep(1000);
                    e.Item.Selected = false;
                }
            }
        }

        public void StartCamera(Camera camera)
        {
            if (presenter == null)
            {
                // Not shown yet (e.g. just reopened at login): Initialize opens the camera when the form is shown.
                this.camera = camera;
                return;
            }

            presenter.StartCameraApp(camera);
        }

        public void StartVideoSource(VideoSourceDto videoSource)
        {
            presenter.StartCameraApp(videoSource);
        }

        private void PDisplayDevices_MouseClick(object sender, MouseEventArgs e)
        {
            presenter.SelectDisplay(e.Location);
        }

        private async void LvTemplates_ItemSelectionChanged(object sender, ListViewItemSelectionChangedEventArgs e)
        {
            if (e.IsSelected && e.Item.Tag is Template template)
            {
                presenter.StartTemplate(template);
                await Task.Delay(1000);
                e.Item.Selected = false;
            }
        }

        public void StartTemplate(Template template)
        {
            presenter.StartTemplate(template);
        }

        public void ShowGridInfo(Socket sequenceSocket, int gridId, string secondsLeft)
        {
            presenter?.ShowGridInfo(sequenceSocket, gridId, secondsLeft);
        }

        protected override void ShowSequenceProcessData(SequenceProcessInfo sequenceProcess)
        {
            presenter.ShowSequenceProcessData(sequenceProcess);
        }

        private void ControlCenter_ResizeEnd(object sender, EventArgs e)
        {
            CachedDisplays = null;
        }
    }
}
