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
            using var image = new Bitmap(window.Width, window.Height);
            // Capture only this synthetic window. The desktop may contain other applications.
            using (var canvas = Graphics.FromImage(image))
            {
                var dc = canvas.GetHdc();
                try { Assert.IsTrue(PrintWindow(window.Handle, dc, 2)); }
                finally { canvas.ReleaseHdc(dc); }
            }
            image.Save(Path.Combine(output, filename), ImageFormat.Png);
        }
    }
}
