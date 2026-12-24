using System.ComponentModel;
using System.Windows.Forms;
using BulkCrapUninstaller.Functions.Tracking;

namespace BulkCrapUninstaller.Forms
{
    partial class JunkRemoveWindow
    {



        private IContainer components = null;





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
            components = new Container();
            ComponentResourceManager resources = new ComponentResourceManager(typeof(JunkRemoveWindow));
            exportDialog = new SaveFileDialog();
            buttonCancel = new Button();
            buttonAccept = new Button();
            buttonExport = new Button();
            comboBoxChecker = new ComboBox();
            checkBoxHideLowConfidence = new CheckBox();
            panel1 = new Panel();
            groupBox1 = new GroupBox();
            objectListViewMain = new ModelList.ModelListView<UninstallTools.Junk.Containers.IJunkResult>();
            olvColumnPath = new ModelList.ModelColumn<UninstallTools.Junk.Containers.IJunkResult>();
            olvColumnSafety = new ModelList.ModelColumn<UninstallTools.Junk.Containers.IJunkResult>();
            olvColumnUninstallerName = new ModelList.ModelColumn<UninstallTools.Junk.Containers.IJunkResult>();
            flowLayoutPanel1 = new FlowLayoutPanel();
            headerIntro = new Label();
            headerConfTitle = new Label();
            headerConfInfo = new Label();
            usageTracker1 = new UsageTracker();
            listViewContextMenuStrip = new ContextMenuStrip(components);
            openToolStripMenuItem = new ToolStripMenuItem();
            toolStripSeparator1 = new ToolStripSeparator();
            copyToClipboardToolStripMenuItem = new ToolStripMenuItem();
            detailsToolStripMenuItem = new ToolStripMenuItem();
            panel1.SuspendLayout();
            groupBox1.SuspendLayout();

            flowLayoutPanel1.SuspendLayout();
            listViewContextMenuStrip.SuspendLayout();
            SuspendLayout();



            exportDialog.DefaultExt = "txt";
            exportDialog.FileName = "New BCUninstaller Junk Export";
            resources.ApplyResources(exportDialog, "exportDialog");
            exportDialog.RestoreDirectory = true;
            exportDialog.FileOk += exportDialog_FileOk;



            resources.ApplyResources(buttonCancel, "buttonCancel");
            buttonCancel.DialogResult = DialogResult.Cancel;
            buttonCancel.Name = "buttonCancel";
            buttonCancel.UseVisualStyleBackColor = true;



            resources.ApplyResources(buttonAccept, "buttonAccept");
            buttonAccept.Name = "buttonAccept";
            buttonAccept.UseVisualStyleBackColor = true;
            buttonAccept.Click += buttonAccept_Click;



            resources.ApplyResources(buttonExport, "buttonExport");
            buttonExport.Name = "buttonExport";
            buttonExport.UseVisualStyleBackColor = true;
            buttonExport.Click += buttonExport_Click;



            comboBoxChecker.DropDownStyle = ComboBoxStyle.DropDownList;
            comboBoxChecker.FormattingEnabled = true;
            resources.ApplyResources(comboBoxChecker, "comboBoxChecker");
            comboBoxChecker.Name = "comboBoxChecker";
            comboBoxChecker.DropDown += comboBoxChecker_DropDown;
            comboBoxChecker.SelectedIndexChanged += comboBoxChecker_SelectedIndexChanged;
            comboBoxChecker.DropDownClosed += comboBoxChecker_DropDownClosed;



            resources.ApplyResources(checkBoxHideLowConfidence, "checkBoxHideLowConfidence");
            checkBoxHideLowConfidence.Checked = true;
            checkBoxHideLowConfidence.CheckState = CheckState.Checked;
            checkBoxHideLowConfidence.Name = "checkBoxHideLowConfidence";
            checkBoxHideLowConfidence.UseVisualStyleBackColor = true;
            checkBoxHideLowConfidence.CheckedChanged += checkBoxHideLowConfidence_CheckedChanged;
            checkBoxHideLowConfidence.Click += checkBoxHideLowConfidence_Click;



            panel1.Controls.Add(buttonAccept);
            panel1.Controls.Add(buttonCancel);
            panel1.Controls.Add(checkBoxHideLowConfidence);
            panel1.Controls.Add(comboBoxChecker);
            panel1.Controls.Add(buttonExport);
            resources.ApplyResources(panel1, "panel1");
            panel1.Name = "panel1";



            groupBox1.Controls.Add(objectListViewMain);
            groupBox1.Controls.Add(flowLayoutPanel1);
            resources.ApplyResources(groupBox1, "groupBox1");
            groupBox1.Name = "groupBox1";
            groupBox1.TabStop = false;



            objectListViewMain.AllColumns.Add(olvColumnPath);
            objectListViewMain.AllColumns.Add(olvColumnSafety);
            objectListViewMain.AllColumns.Add(olvColumnUninstallerName);
            objectListViewMain.RowChecks = true;
            objectListViewMain.Virtualize = true;
            objectListViewMain.Columns.AddRange(new ColumnHeader[] { olvColumnPath, olvColumnSafety, olvColumnUninstallerName });
            resources.ApplyResources(objectListViewMain, "objectListViewMain");
            objectListViewMain.FullRowSelect = true;
            objectListViewMain.GridLines = true;
            objectListViewMain.Name = "objectListViewMain";
            objectListViewMain.ShowItemToolTips = true;
            objectListViewMain.UseCompatibleStateImageBehavior = false;
            objectListViewMain.View = View.Details;
            objectListViewMain.CellDoubleClick += objectListViewMain_CellDoubleClick;
            objectListViewMain.CellRightClick += objectListViewMain_CellRightClick;



            resources.ApplyResources(olvColumnPath, "olvColumnPath");



            resources.ApplyResources(olvColumnSafety, "olvColumnSafety");



            resources.ApplyResources(olvColumnUninstallerName, "olvColumnUninstallerName");



            resources.ApplyResources(flowLayoutPanel1, "flowLayoutPanel1");
            flowLayoutPanel1.Controls.Add(headerIntro);
            flowLayoutPanel1.Controls.Add(headerConfTitle);
            flowLayoutPanel1.Controls.Add(headerConfInfo);
            flowLayoutPanel1.Name = "flowLayoutPanel1";



            resources.ApplyResources(headerIntro, "headerIntro");
            headerIntro.Name = "headerIntro";



            resources.ApplyResources(headerConfTitle, "headerConfTitle");
            headerConfTitle.Name = "headerConfTitle";



            resources.ApplyResources(headerConfInfo, "headerConfInfo");
            headerConfInfo.Name = "headerConfInfo";



            usageTracker1.ContainerControl = this;



            listViewContextMenuStrip.Items.AddRange(new ToolStripItem[] { openToolStripMenuItem, toolStripSeparator1, copyToClipboardToolStripMenuItem, detailsToolStripMenuItem });
            listViewContextMenuStrip.Name = "listViewContextMenuStrip";
            resources.ApplyResources(listViewContextMenuStrip, "listViewContextMenuStrip");



            resources.ApplyResources(openToolStripMenuItem, "openToolStripMenuItem");
            openToolStripMenuItem.Image = Properties.Resources.folderopen;
            openToolStripMenuItem.Name = "openToolStripMenuItem";
            openToolStripMenuItem.Click += openToolStripMenuItem_Click;



            toolStripSeparator1.Name = "toolStripSeparator1";
            resources.ApplyResources(toolStripSeparator1, "toolStripSeparator1");



            copyToClipboardToolStripMenuItem.Image = Properties.Resources.pagecopy;
            copyToClipboardToolStripMenuItem.Name = "copyToClipboardToolStripMenuItem";
            resources.ApplyResources(copyToClipboardToolStripMenuItem, "copyToClipboardToolStripMenuItem");
            copyToClipboardToolStripMenuItem.Click += copyToClipboardToolStripMenuItem_Click;



            detailsToolStripMenuItem.Image = Properties.Resources.magnifybrowse;
            detailsToolStripMenuItem.Name = "detailsToolStripMenuItem";
            resources.ApplyResources(detailsToolStripMenuItem, "detailsToolStripMenuItem");
            detailsToolStripMenuItem.Click += detailsToolStripMenuItem_Click;



            AcceptButton = buttonAccept;
            resources.ApplyResources(this, "$this");
            AutoScaleMode = AutoScaleMode.Font;
            CancelButton = buttonCancel;
            Controls.Add(groupBox1);
            Controls.Add(panel1);
            Name = "JunkRemoveWindow";
            panel1.ResumeLayout(false);
            panel1.PerformLayout();
            groupBox1.ResumeLayout(false);
            groupBox1.PerformLayout();

            flowLayoutPanel1.ResumeLayout(false);
            flowLayoutPanel1.PerformLayout();
            listViewContextMenuStrip.ResumeLayout(false);
            ResumeLayout(false);

        }

        #endregion

        private SaveFileDialog exportDialog;
        private Button buttonCancel;
        private Button buttonAccept;
        private Button buttonExport;
        private ComboBox comboBoxChecker;
        private CheckBox checkBoxHideLowConfidence;
        private Panel panel1;
        private GroupBox groupBox1;
        private ModelList.ModelListView<UninstallTools.Junk.Containers.IJunkResult> objectListViewMain;
        private ModelList.ModelColumn<UninstallTools.Junk.Containers.IJunkResult> olvColumnPath;
        private ModelList.ModelColumn<UninstallTools.Junk.Containers.IJunkResult> olvColumnSafety;
        private ModelList.ModelColumn<UninstallTools.Junk.Containers.IJunkResult> olvColumnUninstallerName;
        private UsageTracker usageTracker1;
        private FlowLayoutPanel flowLayoutPanel1;
        private Label headerConfInfo;
        private Label headerIntro;
        private Label headerConfTitle;
        private ContextMenuStrip listViewContextMenuStrip;
        private ToolStripMenuItem openToolStripMenuItem;
        private ToolStripSeparator toolStripSeparator1;
        private ToolStripMenuItem copyToClipboardToolStripMenuItem;
        private ToolStripMenuItem detailsToolStripMenuItem;
    }
}