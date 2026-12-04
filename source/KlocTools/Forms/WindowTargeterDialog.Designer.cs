namespace Klocman.Forms
{
    partial class WindowTargeterDialog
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

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(WindowTargeterDialog));
            windowTargeter1 = new Klocman.Controls.WindowTargeter();
            SuspendLayout();



            resources.ApplyResources(windowTargeter1, "windowTargeter1");
            windowTargeter1.Name = "windowTargeter1";



            resources.ApplyResources(this, "$this");
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            Controls.Add(windowTargeter1);
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedToolWindow;
            Name = "WindowTargeterDialog";
            ResumeLayout(false);

        }

        #endregion

        private Controls.WindowTargeter windowTargeter1;
    }
}