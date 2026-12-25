using System.Drawing;
using System.Windows.Forms;

namespace Klocman.Forms.Tools
{

    public class StandardSystemColorTable : ProfessionalColorTable
    {
        public override Color ToolStripGradientBegin => SystemColors.Control;
        public override Color ToolStripGradientMiddle => SystemColors.Control;
        public override Color ToolStripGradientEnd => SystemColors.Control;
        public override Color MenuStripGradientBegin => SystemColors.MenuBar;
        public override Color MenuStripGradientEnd => SystemColors.MenuBar;
        public override Color StatusStripGradientBegin => SystemColors.MenuBar;
        public override Color StatusStripGradientEnd => SystemColors.MenuBar;
    }


}