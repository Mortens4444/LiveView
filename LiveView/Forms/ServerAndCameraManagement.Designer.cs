namespace LiveView.Forms
{
    partial class ServerAndCameraManagement
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            var resources = new System.ComponentModel.ComponentResourceManager(typeof(ServerAndCameraManagement));
            var treeNode4 = new System.Windows.Forms.TreeNode("Servers", 0, 0);
            var treeNode5 = new System.Windows.Forms.TreeNode("DB servers", 7, 7);
            var treeNode6 = new System.Windows.Forms.TreeNode("Agents", 8, 8);
            var treeNode7 = new System.Windows.Forms.TreeNode("Web server", 9, 9);
            var treeNode8 = new System.Windows.Forms.TreeNode("LiveView server", 10, 10);
            var treeNode9 = new System.Windows.Forms.TreeNode("VNC clients", 12, 12);
            ttHint = new System.Windows.Forms.ToolTip(components);
            ilImages = new System.Windows.Forms.ImageList(components);
            btnMotionDetection = new System.Windows.Forms.Button();
            btnNewDbServer = new System.Windows.Forms.Button();
            lblHorizontalLine = new System.Windows.Forms.Label();
            rbCameraName = new System.Windows.Forms.RadioButton();
            lblSynchronizeBy = new System.Windows.Forms.Label();
            rbRecorderIndex = new System.Windows.Forms.RadioButton();
            btnClose = new System.Windows.Forms.Button();
            btnProperties = new System.Windows.Forms.Button();
            rbGuid = new System.Windows.Forms.RadioButton();
            btnSynchronize = new System.Windows.Forms.Button();
            tvServersAndCameras = new Mtf.Controls.MtfTreeView();
            btnNewVideoServer = new System.Windows.Forms.Button();
            btnModify = new System.Windows.Forms.Button();
            btnRemove = new System.Windows.Forms.Button();
            btnNewCamera = new System.Windows.Forms.Button();
            btnStart = new System.Windows.Forms.Button();
            btnStop = new System.Windows.Forms.Button();
            btnRestart = new System.Windows.Forms.Button();
            gbRegisteredServersAndCameras = new System.Windows.Forms.GroupBox();
            axVideoServer = new AxVIDEOCONTROL4Lib.AxVideoServer();
            pMain = new System.Windows.Forms.Panel();
            gbRegisteredServersAndCameras.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)axVideoServer).BeginInit();
            pMain.SuspendLayout();
            SuspendLayout();
            // 
            // ilImages
            // 
            ilImages.ColorDepth = System.Windows.Forms.ColorDepth.Depth8Bit;
            ilImages.ImageStream = (System.Windows.Forms.ImageListStreamer)resources.GetObject("ilImages.ImageStream");
            ilImages.TransparentColor = System.Drawing.Color.Transparent;
            ilImages.Images.SetKeyName(0, "videoservers.ico");
            ilImages.Images.SetKeyName(1, "videoserver.ico");
            ilImages.Images.SetKeyName(2, "cam 0.ico");
            ilImages.Images.SetKeyName(3, "videoserver_mod.ico");
            ilImages.Images.SetKeyName(4, "cammod.ico");
            ilImages.Images.SetKeyName(5, "videoserver_del.ico");
            ilImages.Images.SetKeyName(6, "camdel.ico");
            ilImages.Images.SetKeyName(7, "db_server.ico");
            ilImages.Images.SetKeyName(8, "user_black_female.ico");
            ilImages.Images.SetKeyName(9, "web_server.ico");
            // 
            // btnMotionDetection
            // 
            btnMotionDetection.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnMotionDetection.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
            btnMotionDetection.Location = new System.Drawing.Point(495, 220);
            btnMotionDetection.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnMotionDetection.Name = "btnMotionDetection";
            btnMotionDetection.Size = new System.Drawing.Size(179, 27);
            btnMotionDetection.TabIndex = 10;
            btnMotionDetection.Text = "Motion detection";
            btnMotionDetection.UseVisualStyleBackColor = true;
            btnMotionDetection.Click += BtnMotionDetection_Click;
            // 
            // btnNewDbServer
            // 
            btnNewDbServer.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnNewDbServer.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
            btnNewDbServer.Location = new System.Drawing.Point(495, 53);
            btnNewDbServer.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnNewDbServer.Name = "btnNewDbServer";
            btnNewDbServer.Size = new System.Drawing.Size(179, 27);
            btnNewDbServer.TabIndex = 9;
            btnNewDbServer.Text = "New DB server";
            btnNewDbServer.UseVisualStyleBackColor = true;
            btnNewDbServer.Click += BtnNewDBServer_Click;
            // 
            // lblHorizontalLine
            // 
            lblHorizontalLine.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
            lblHorizontalLine.BorderStyle = System.Windows.Forms.BorderStyle.Fixed3D;
            lblHorizontalLine.Location = new System.Drawing.Point(500, 353);
            lblHorizontalLine.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            lblHorizontalLine.Name = "lblHorizontalLine";
            lblHorizontalLine.Size = new System.Drawing.Size(168, 1);
            lblHorizontalLine.TabIndex = 8;
            // 
            // rbCameraName
            // 
            rbCameraName.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
            rbCameraName.Location = new System.Drawing.Point(500, 408);
            rbCameraName.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            rbCameraName.Name = "rbCameraName";
            rbCameraName.Size = new System.Drawing.Size(170, 19);
            rbCameraName.TabIndex = 3;
            rbCameraName.Text = "Camera name";
            rbCameraName.UseVisualStyleBackColor = true;
            // 
            // lblSynchronizeBy
            // 
            lblSynchronizeBy.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
            lblSynchronizeBy.AutoSize = true;
            lblSynchronizeBy.Location = new System.Drawing.Point(495, 328);
            lblSynchronizeBy.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            lblSynchronizeBy.Name = "lblSynchronizeBy";
            lblSynchronizeBy.Size = new System.Drawing.Size(87, 15);
            lblSynchronizeBy.TabIndex = 7;
            lblSynchronizeBy.Text = "Synchronize by";
            // 
            // rbRecorderIndex
            // 
            rbRecorderIndex.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
            rbRecorderIndex.Location = new System.Drawing.Point(500, 383);
            rbRecorderIndex.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            rbRecorderIndex.Name = "rbRecorderIndex";
            rbRecorderIndex.Size = new System.Drawing.Size(170, 19);
            rbRecorderIndex.TabIndex = 2;
            rbRecorderIndex.Text = "Recorder index";
            rbRecorderIndex.UseVisualStyleBackColor = true;
            // 
            // btnClose
            // 
            btnClose.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
            btnClose.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            btnClose.Location = new System.Drawing.Point(500, 485);
            btnClose.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnClose.Name = "btnClose";
            btnClose.Size = new System.Drawing.Size(174, 27);
            btnClose.TabIndex = 1;
            btnClose.Text = "Close";
            btnClose.UseVisualStyleBackColor = true;
            btnClose.Click += BtnClose_Click;
            // 
            // btnProperties
            // 
            btnProperties.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnProperties.Enabled = false;
            btnProperties.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
            btnProperties.Location = new System.Drawing.Point(495, 187);
            btnProperties.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnProperties.Name = "btnProperties";
            btnProperties.Size = new System.Drawing.Size(179, 27);
            btnProperties.TabIndex = 6;
            btnProperties.Text = "Properties";
            btnProperties.UseVisualStyleBackColor = true;
            btnProperties.Click += BtnProperties_Click;
            // 
            // rbGuid
            // 
            rbGuid.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
            rbGuid.Checked = true;
            rbGuid.Location = new System.Drawing.Point(500, 358);
            rbGuid.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            rbGuid.Name = "rbGuid";
            rbGuid.Size = new System.Drawing.Size(170, 19);
            rbGuid.TabIndex = 1;
            rbGuid.TabStop = true;
            rbGuid.Text = "GUID";
            rbGuid.UseVisualStyleBackColor = true;
            // 
            // btnSynchronize
            // 
            btnSynchronize.Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right;
            btnSynchronize.Location = new System.Drawing.Point(500, 444);
            btnSynchronize.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnSynchronize.Name = "btnSynchronize";
            btnSynchronize.Size = new System.Drawing.Size(160, 27);
            btnSynchronize.TabIndex = 0;
            btnSynchronize.Text = "Synchronize";
            btnSynchronize.UseVisualStyleBackColor = true;
            btnSynchronize.Click += BtnSynchronize_Click;
            // 
            // tvServersAndCameras
            // 
            tvServersAndCameras.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
            tvServersAndCameras.CheckBoxBackground = System.Drawing.SystemColors.Window;
            tvServersAndCameras.DrawDefaultImageToNodes = true;
            tvServersAndCameras.FullRowSelect = true;
            tvServersAndCameras.HideSelection = false;
            tvServersAndCameras.ImageIndex = 0;
            tvServersAndCameras.ImageList = ilImages;
            tvServersAndCameras.LineStyle = System.Drawing.Drawing2D.DashStyle.Dot;
            tvServersAndCameras.Location = new System.Drawing.Point(7, 20);
            tvServersAndCameras.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            tvServersAndCameras.MultiSelect = false;
            tvServersAndCameras.Name = "tvServersAndCameras";
            treeNode4.ImageIndex = 0;
            treeNode4.Name = "Servers";
            treeNode4.SelectedImageIndex = 0;
            treeNode4.Text = "Servers";
            treeNode5.ImageIndex = 7;
            treeNode5.Name = "DBServers";
            treeNode5.SelectedImageIndex = 7;
            treeNode5.Text = "DB servers";
            treeNode6.ImageIndex = 8;
            treeNode6.Name = "Agents";
            treeNode6.SelectedImageIndex = 8;
            treeNode6.Text = "Agents";
            treeNode7.ImageIndex = 9;
            treeNode7.Name = "WebServer";
            treeNode7.SelectedImageIndex = 9;
            treeNode7.Text = "Web server";
            treeNode8.ImageIndex = 10;
            treeNode8.Name = "LiveViewServer";
            treeNode8.SelectedImageIndex = 10;
            treeNode8.Text = "LiveView server";
            treeNode9.ImageIndex = 12;
            treeNode9.Name = "VncClients";
            treeNode9.SelectedImageIndex = 12;
            treeNode9.Text = "VNC clients";
            tvServersAndCameras.Nodes.AddRange(new System.Windows.Forms.TreeNode[] { treeNode4, treeNode5, treeNode6, treeNode7, treeNode8, treeNode9 });
            tvServersAndCameras.SelectedImageIndex = 0;
            tvServersAndCameras.ShowNodeToolTips = true;
            tvServersAndCameras.ShowPlusMinusOnRootNodes = true;
            tvServersAndCameras.ShowRootLines = false;
            tvServersAndCameras.Size = new System.Drawing.Size(480, 451);
            tvServersAndCameras.StateImageOrCheckBoxOnLeft = false;
            tvServersAndCameras.TabIndex = 0;
            tvServersAndCameras.TickColor = System.Drawing.Color.Green;
            tvServersAndCameras.AfterSelect += TvServersAndCameras_AfterSelect;
            // 
            // btnNewVideoServer
            // 
            btnNewVideoServer.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnNewVideoServer.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
            btnNewVideoServer.Location = new System.Drawing.Point(495, 20);
            btnNewVideoServer.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnNewVideoServer.Name = "btnNewVideoServer";
            btnNewVideoServer.Size = new System.Drawing.Size(179, 27);
            btnNewVideoServer.TabIndex = 1;
            btnNewVideoServer.Text = "New video server";
            btnNewVideoServer.UseVisualStyleBackColor = true;
            btnNewVideoServer.Click += BtnNewVideoServer_Click;
            // 
            // btnModify
            // 
            btnModify.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnModify.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
            btnModify.Location = new System.Drawing.Point(495, 120);
            btnModify.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnModify.Name = "btnModify";
            btnModify.Size = new System.Drawing.Size(179, 27);
            btnModify.TabIndex = 3;
            btnModify.Text = "Modify";
            btnModify.UseVisualStyleBackColor = true;
            btnModify.Click += BtnModify_Click;
            // 
            // btnRemove
            // 
            btnRemove.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnRemove.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
            btnRemove.Location = new System.Drawing.Point(495, 153);
            btnRemove.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnRemove.Name = "btnRemove";
            btnRemove.Size = new System.Drawing.Size(179, 27);
            btnRemove.TabIndex = 4;
            btnRemove.Text = "Remove";
            btnRemove.UseVisualStyleBackColor = true;
            btnRemove.Click += BtnRemove_Click;
            // 
            // btnNewCamera
            // 
            btnNewCamera.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnNewCamera.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
            btnNewCamera.Location = new System.Drawing.Point(495, 87);
            btnNewCamera.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnNewCamera.Name = "btnNewCamera";
            btnNewCamera.Size = new System.Drawing.Size(179, 27);
            btnNewCamera.TabIndex = 2;
            btnNewCamera.Text = "New camera";
            btnNewCamera.UseVisualStyleBackColor = true;
            btnNewCamera.Click += BtnNewCamera_Click;
            // 
            // btnStart
            // 
            btnStart.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnStart.Enabled = false;
            btnStart.Location = new System.Drawing.Point(495, 253);
            btnStart.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnStart.Name = "btnStart";
            btnStart.Size = new System.Drawing.Size(87, 27);
            btnStart.TabIndex = 11;
            btnStart.Text = "Start";
            btnStart.UseVisualStyleBackColor = true;
            btnStart.Click += BtnStart_Click;
            // 
            // btnStop
            // 
            btnStop.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnStop.Enabled = false;
            btnStop.Location = new System.Drawing.Point(587, 253);
            btnStop.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnStop.Name = "btnStop";
            btnStop.Size = new System.Drawing.Size(87, 27);
            btnStop.TabIndex = 12;
            btnStop.Text = "Stop";
            btnStop.UseVisualStyleBackColor = true;
            btnStop.Click += BtnStop_Click;
            // 
            // btnRestart
            // 
            btnRestart.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            btnRestart.Enabled = false;
            btnRestart.Location = new System.Drawing.Point(495, 286);
            btnRestart.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            btnRestart.Name = "btnRestart";
            btnRestart.Size = new System.Drawing.Size(179, 27);
            btnRestart.TabIndex = 13;
            btnRestart.Text = "Restart";
            btnRestart.UseVisualStyleBackColor = true;
            btnRestart.Click += BtnRestart_Click;
            // 
            // gbRegisteredServersAndCameras
            // 
            gbRegisteredServersAndCameras.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right;
            gbRegisteredServersAndCameras.Controls.Add(axVideoServer);
            gbRegisteredServersAndCameras.Controls.Add(btnMotionDetection);
            gbRegisteredServersAndCameras.Controls.Add(btnNewDbServer);
            gbRegisteredServersAndCameras.Controls.Add(lblHorizontalLine);
            gbRegisteredServersAndCameras.Controls.Add(rbCameraName);
            gbRegisteredServersAndCameras.Controls.Add(lblSynchronizeBy);
            gbRegisteredServersAndCameras.Controls.Add(rbRecorderIndex);
            gbRegisteredServersAndCameras.Controls.Add(btnProperties);
            gbRegisteredServersAndCameras.Controls.Add(rbGuid);
            gbRegisteredServersAndCameras.Controls.Add(btnSynchronize);
            gbRegisteredServersAndCameras.Controls.Add(tvServersAndCameras);
            gbRegisteredServersAndCameras.Controls.Add(btnNewVideoServer);
            gbRegisteredServersAndCameras.Controls.Add(btnModify);
            gbRegisteredServersAndCameras.Controls.Add(btnRemove);
            gbRegisteredServersAndCameras.Controls.Add(btnNewCamera);
            gbRegisteredServersAndCameras.Controls.Add(btnStart);
            gbRegisteredServersAndCameras.Controls.Add(btnStop);
            gbRegisteredServersAndCameras.Controls.Add(btnRestart);
            gbRegisteredServersAndCameras.Location = new System.Drawing.Point(0, 0);
            gbRegisteredServersAndCameras.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            gbRegisteredServersAndCameras.Name = "gbRegisteredServersAndCameras";
            gbRegisteredServersAndCameras.Padding = new System.Windows.Forms.Padding(4, 3, 4, 3);
            gbRegisteredServersAndCameras.Size = new System.Drawing.Size(681, 479);
            gbRegisteredServersAndCameras.TabIndex = 0;
            gbRegisteredServersAndCameras.TabStop = false;
            gbRegisteredServersAndCameras.Text = "Registered servers and cameras";
            // 
            // axVideoServer
            // 
            axVideoServer.Enabled = true;
            axVideoServer.Location = new System.Drawing.Point(495, 253);
            axVideoServer.Name = "axVideoServer";
            axVideoServer.OcxState = (System.Windows.Forms.AxHost.State)resources.GetObject("axVideoServer.OcxState");
            axVideoServer.Size = new System.Drawing.Size(100, 50);
            axVideoServer.TabIndex = 26;
            axVideoServer.Visible = false;
            // 
            // pMain
            // 
            pMain.Controls.Add(btnClose);
            pMain.Controls.Add(gbRegisteredServersAndCameras);
            pMain.Dock = System.Windows.Forms.DockStyle.Fill;
            pMain.Location = new System.Drawing.Point(0, 0);
            pMain.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            pMain.Name = "pMain";
            pMain.Size = new System.Drawing.Size(681, 515);
            pMain.TabIndex = 2;
            // 
            // ServerAndCameraManagement
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(681, 515);
            Controls.Add(pMain);
            Icon = (System.Drawing.Icon)resources.GetObject("$this.Icon");
            Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            MinimumSize = new System.Drawing.Size(541, 545);
            Name = "ServerAndCameraManagement";
            StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            Text = "Servers and cameras";
            Shown += ServerAndCameraManagement_Shown;
            gbRegisteredServersAndCameras.ResumeLayout(false);
            gbRegisteredServersAndCameras.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)axVideoServer).EndInit();
            pMain.ResumeLayout(false);
            ResumeLayout(false);
        }

        #endregion

        private System.Windows.Forms.ToolTip ttHint;
        private System.Windows.Forms.ImageList ilImages;
        private System.Windows.Forms.Button btnMotionDetection;
        private System.Windows.Forms.Button btnNewDbServer;
        private System.Windows.Forms.Label lblHorizontalLine;
        private System.Windows.Forms.RadioButton rbCameraName;
        private System.Windows.Forms.Label lblSynchronizeBy;
        private System.Windows.Forms.RadioButton rbRecorderIndex;
        private System.Windows.Forms.Button btnClose;
        private System.Windows.Forms.Button btnProperties;
        private System.Windows.Forms.RadioButton rbGuid;
        private System.Windows.Forms.Button btnSynchronize;
        private Mtf.Controls.MtfTreeView tvServersAndCameras;
        private System.Windows.Forms.Button btnNewVideoServer;
        private System.Windows.Forms.Button btnModify;
        private System.Windows.Forms.Button btnRemove;
        private System.Windows.Forms.Button btnNewCamera;
        private System.Windows.Forms.Button btnStart;
        private System.Windows.Forms.Button btnStop;
        private System.Windows.Forms.Button btnRestart;
        private System.Windows.Forms.GroupBox gbRegisteredServersAndCameras;
        private System.Windows.Forms.Panel pMain;
        private AxVIDEOCONTROL4Lib.AxVideoServer axVideoServer;
    }
}