namespace UniversalUninstaller
{
    partial class TargetList
    {

        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Component Designer generated code

        /// <summary> 
        /// Required method for Designer support - do not modify 
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(TargetList));
            toolStrip1 = new System.Windows.Forms.ToolStrip();
            toolStripButtonSelAll = new System.Windows.Forms.ToolStripButton();
            toolStripSeparator1 = new System.Windows.Forms.ToolStripSeparator();
            toolStripButtonExpand = new System.Windows.Forms.ToolStripButton();
            toolStripButtonCollapse = new System.Windows.Forms.ToolStripButton();
            treeListView1 = new System.Windows.Forms.TreeView();
            toolStrip1.SuspendLayout();
            SuspendLayout();

            toolStrip1.ImageScalingSize = new System.Drawing.Size(22, 22);
            toolStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { toolStripButtonSelAll, toolStripSeparator1, toolStripButtonExpand, toolStripButtonCollapse });
            resources.ApplyResources(toolStrip1, "toolStrip1");
            toolStrip1.Name = "toolStrip1";

            resources.ApplyResources(toolStripButtonSelAll, "toolStripButtonSelAll");
            toolStripButtonSelAll.Name = "toolStripButtonSelAll";
            toolStripButtonSelAll.Click += toolStripButtonSelAll_Click;

            toolStripSeparator1.Name = "toolStripSeparator1";
            resources.ApplyResources(toolStripSeparator1, "toolStripSeparator1");

            toolStripButtonExpand.Image = Properties.Resources.section_expand_all;
            resources.ApplyResources(toolStripButtonExpand, "toolStripButtonExpand");
            toolStripButtonExpand.Name = "toolStripButtonExpand";
            toolStripButtonExpand.Click += expand_Click;

            toolStripButtonCollapse.Image = Properties.Resources.section_collapse_all;
            resources.ApplyResources(toolStripButtonCollapse, "toolStripButtonCollapse");
            toolStripButtonCollapse.Name = "toolStripButtonCollapse";
            toolStripButtonCollapse.Click += collapse_Click;

            resources.ApplyResources(treeListView1, "treeListView1");
            treeListView1.Name = "treeListView1";
            treeListView1.CheckBoxes = true;
            treeListView1.HideSelection = false;
            treeListView1.ShowNodeToolTips = true;
            treeListView1.AfterCheck += TreeAfterCheck;
            treeListView1.BeforeExpand += TreeBeforeExpand;
            treeListView1.NodeMouseDoubleClick += OpenLocation;

            resources.ApplyResources(this, "$this");
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            Controls.Add(treeListView1);
            Controls.Add(toolStrip1);
            Name = "TargetList";
            toolStrip1.ResumeLayout(false);
            toolStrip1.PerformLayout();
            ResumeLayout(false);
            PerformLayout();

        }

        #endregion

        private System.Windows.Forms.ToolStrip toolStrip1;
        private System.Windows.Forms.ToolStripButton toolStripButtonSelAll;
        private System.Windows.Forms.TreeView treeListView1;
        private System.Windows.Forms.ToolStripButton toolStripButtonExpand;
        private System.Windows.Forms.ToolStripButton toolStripButtonCollapse;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator1;
    }
}
