using Mtf.Network.Enums;
using System;
using System.Windows.Forms;

namespace LiveView.Forms
{
    partial class VncClientForm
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
            pbScreen = new PictureBox();
            tsTools = new ToolStrip();
            tsbRecord = new ToolStripButton();
            tslRecording = new ToolStripLabel();
            ((System.ComponentModel.ISupportInitialize)pbScreen).BeginInit();
            tsTools.SuspendLayout();
            SuspendLayout();
            // 
            // pbScreen
            // 
            pbScreen.Dock = DockStyle.Fill;
            pbScreen.Location = new System.Drawing.Point(0, 25);
            pbScreen.Name = "pbScreen";
            pbScreen.Size = new System.Drawing.Size(800, 450);
            pbScreen.SizeMode = PictureBoxSizeMode.StretchImage;
            pbScreen.TabIndex = 0;
            pbScreen.TabStop = false;
            pbScreen.MouseDown += VncClient_MouseDown;
            pbScreen.MouseMove += VncClient_MouseMove;
            pbScreen.MouseUp += VncClient_MouseUp;
            // 
            // tsTools
            // 
            tsTools.GripStyle = ToolStripGripStyle.Hidden;
            tsTools.Items.AddRange(new ToolStripItem[] { tsbRecord, tslRecording });
            tsTools.Location = new System.Drawing.Point(0, 0);
            tsTools.Name = "tsTools";
            tsTools.Size = new System.Drawing.Size(800, 25);
            tsTools.TabIndex = 1;
            // 
            // tsbRecord
            // 
            tsbRecord.DisplayStyle = ToolStripItemDisplayStyle.Text;
            tsbRecord.Name = "tsbRecord";
            tsbRecord.Size = new System.Drawing.Size(90, 22);
            tsbRecord.Text = "Start recording";
            tsbRecord.Click += TsbRecord_Click;
            // 
            // tslRecording
            // 
            tslRecording.Name = "tslRecording";
            tslRecording.Size = new System.Drawing.Size(0, 22);
            tslRecording.Click += TslRecording_Click;
            // 
            // VncClientForm
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(800, 475);
            Controls.Add(pbScreen);
            Controls.Add(tsTools);
            Name = "VncClientForm";
            StartPosition = FormStartPosition.CenterScreen;
            Text = "VNC client";
            FormClosing += VncClientForm_FormClosing;
            KeyPress += VncClientForm_KeyPress;
            MouseWheel += VncClient_Wheel;
            ((System.ComponentModel.ISupportInitialize)pbScreen).EndInit();
            tsTools.ResumeLayout(false);
            tsTools.PerformLayout();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private PictureBox pbScreen;
        private ToolStrip tsTools;
        private ToolStripButton tsbRecord;
        private ToolStripLabel tslRecording;
    }
}