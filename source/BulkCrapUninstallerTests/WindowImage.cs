using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests;

internal static class WindowImage
{
    [DllImport("user32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintWindow(IntPtr window, IntPtr target, uint flags);

    internal static void Capture(Form window, string filename)
    {
        var output = Environment.GetEnvironmentVariable("BCU_TEST_SCREENSHOTS");
        if (!string.IsNullOrEmpty(output))
        {
            Directory.CreateDirectory(output);
            window.Refresh();
            Application.DoEvents();
            using var image = new Bitmap(window.Width, window.Height);
            // Capture only this synthetic window. The desktop may contain other applications.
            using (var canvas = Graphics.FromImage(image))
            {
                // DWM can return a black client area on hosted Windows desktops.
                // Retry through WM_PRINT without capturing the desktop.
                foreach (var flags in new uint[] { 2, 0 })
                {
                    var dc = canvas.GetHdc();
                    try { Assert.IsTrue(PrintWindow(window.Handle, dc, flags)); }
                    finally { canvas.ReleaseHdc(dc); }
                    if (HasContent(image)) break;
                }
            }
            // Some window managers paint only the frame and the empty client background.
            if (!HasContent(image)) window.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            Assert.IsTrue(HasContent(image), filename);
            image.Save(Path.Combine(output, filename), ImageFormat.Png);
        }
    }

    private static bool HasContent(Bitmap image)
    {
        var sample = image.GetPixel(36, 68);
        for (var y = 68; y < image.Height - 56; y += 7)
            for (var x = 36; x < image.Width - 36; x += 7)
                if (image.GetPixel(x, y) != sample) return true;
        return false;
    }
}
