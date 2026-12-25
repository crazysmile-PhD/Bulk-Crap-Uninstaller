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

    internal static void Primary(Button button)
    {
        if (!SystemInformation.HighContrast)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.BackColor = Color.FromArgb(9, 83, 157);
            button.ForeColor = Color.White;
            button.UseVisualStyleBackColor = false;
        }
    }
}
