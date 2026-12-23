using System.ComponentModel;
using System.Windows.Forms;

namespace Klocman.Controls
{
    partial class PathSelectBox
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

        #region Component Designer generated code

        /// <summary> 
        /// Required method for Designer support - do not modify 
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            ComponentResourceManager resources = new ComponentResourceManager(typeof(PathSelectBox));
            textBox1 = new TextBox();
            button1 = new Button();
            openFileDialog = new OpenFileDialog();
            panel1 = new Panel();
            panel1.SuspendLayout();
            SuspendLayout();



            textBox1.AllowDrop = true;
            resources.ApplyResources(textBox1, "textBox1");
            textBox1.Name = "textBox1";
            textBox1.TextChanged += textBox1_Changed;
            textBox1.DragDrop += OnDragDrop;
            textBox1.DragEnter += OnDragEnter;



            button1.AllowDrop = true;
            resources.ApplyResources(button1, "button1");
            button1.Name = "button1";
            button1.UseVisualStyleBackColor = true;
            button1.Click += button1_Click;
            button1.DragDrop += OnDragDrop;
            button1.DragEnter += OnDragEnter;



            openFileDialog.FileOk += openFileDialog_FileOk;



            panel1.Controls.Add(textBox1);
            resources.ApplyResources(panel1, "panel1");
            panel1.Name = "panel1";



            resources.ApplyResources(this, "$this");
            AutoScaleMode = AutoScaleMode.Font;
            Controls.Add(panel1);
            Controls.Add(button1);
            Name = "PathSelectBox";
            panel1.ResumeLayout(false);
            panel1.PerformLayout();
            ResumeLayout(false);
            PerformLayout();

        }

        #endregion

        private TextBox textBox1;
        private Button button1;
        private OpenFileDialog openFileDialog;
        private Panel panel1;
    }
}
