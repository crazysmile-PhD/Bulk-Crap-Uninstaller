using System.Drawing;
using System.Windows.Forms;

namespace BulkCrapUninstaller.Forms;

internal static class DialogLayout
{
    internal static Button ActionButton(string text) => new()
    {
        Text = text, MinimumSize = new Size(100, 42), AutoSize = true, Padding = new Padding(9, 2, 9, 2),
        UseVisualStyleBackColor = true
    };
}
