using LiveView.Services.VideoServer;
using LiveView.Interfaces;
using LiveView.Presenters;
using Mtf.LanguageService.Windows.Forms;
using Mtf.Permissions.Attributes;
using Mtf.Permissions.Enums;
using System;
using System.Windows.Forms;

namespace LiveView.Forms
{
    public partial class GridManager : BaseView, IGridManagerView
    {
        private GridManagerPresenter presenter;

        public ComboBox CbGrids => cbGrids;

        public ListView LvGridCameras => lvGridCameras;

        public TextBox TbGridName => tbGridName;

        public ToolStripMenuItem TsmiChangeCameraTo => tsmiChangeCameraTo;

        public ToolStripMenuItem TsmiChangeCameraMode => tsmiChangeCameraMode;

        public ToolStripMenuItem TsmiChangeFrameVisibility => tsmiChangeFrameVisibility;

        public ToolStripMenuItem TsmiChangeOsd => tsmiChangeOsd;

        public ToolStripMenuItem TsmiSetDateAndTimeDisplay => tsmiSetDateAndTimeDisplay;

        public GridManager(IServiceProvider serviceProvider) : base(serviceProvider, typeof(GridManagerPresenter))
        {
            InitializeComponent();

            permissionManager.ApplyPermissionsOnControls(this);
            
            Translator.Translate(this);
        }

        [RequirePermission(GridManagementPermissions.Delete)]
        private void BtnDelete_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.DeleteGrid();
        }

        [RequirePermission(GridManagementPermissions.Create)]
        private async void BtnNewGrid_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            // The preview of the grid editor uses the 32-bit video control: a 64-bit LiveView has the editor shown by its 32-bit program.
            if (Environment.Is64BitProcess)
            {
                Enabled = false;
                await VideoWindowProcess.RunAsync(VideoWindows.Grid, permissionManager.CurrentUser?.Tag.Id ?? 0);
                Enabled = true;
                presenter.Load();
                return;
            }

            presenter.ShowDialogWithReload<AddGrid>();
        }

        [RequirePermission(GridManagementPermissions.Update)]
        private void BtnMoveUp_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveCamerasUp();
        }

        [RequirePermission(GridManagementPermissions.Update)]
        private void BtnMoveDown_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.MoveCamerasDown();
        }

        [RequirePermission(GridManagementPermissions.Update)]
        private void BtnModify_Click(object sender, EventArgs e)
        {
            permissionManager.EnsurePermissions();
            presenter.ModifyGrid();
        }

        private void GridManager_Shown(object sender, EventArgs e)
        {
            presenter = Presenter as GridManagerPresenter;
            presenter.Load();
        }

        private void CbGrids_SelectedIndexChanged(object sender, EventArgs e)
        {
            presenter.SelectGrid();
        }
    }
}
