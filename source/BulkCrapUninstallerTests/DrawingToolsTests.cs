using System.Drawing;
using System.IO;
using Klocman.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests
{
    [TestClass]
    public sealed class DrawingToolsTests
    {
        [TestMethod]
        public void CreateOwnedIconFromHandleReturnsUsableClone()
        {
            // GetHicon transfers ownership. SystemIcons.Application.Handle is shared.
            using var source = new Bitmap(32, 32);
            using (var graphics = Graphics.FromImage(source)) graphics.Clear(Color.Turquoise);
            using var ownedIcon = DrawingTools.CreateOwnedIconFromHandle(source.GetHicon());
            Assert.AreEqual(source.Size, ownedIcon.Size);
            using (var before = ownedIcon.ToBitmap())
                Assert.AreEqual(Color.Turquoise.ToArgb(), before.GetPixel(10, 10).ToArgb());

            using var stream = new MemoryStream(DrawingTools.SerializeIcon(ownedIcon), writable: false);
            Assert.IsGreaterThan(0, stream.Length);
            using var restored = new Icon(stream);
            using var pixels = restored.ToBitmap();
            Assert.AreEqual(source.Size, restored.Size);
            Assert.AreEqual(Color.Turquoise.ToArgb(), pixels.GetPixel(10, 10).ToArgb());
        }

        [TestMethod]
        public void SerializingAnImageBackedIconPreservesItsEncodedBytes()
        {
            using var source = new Bitmap(32, 32);
            using var icon = DrawingTools.IconFromImage(source);
            using var expected = new MemoryStream();
            icon.Save(expected);
            CollectionAssert.AreEqual(expected.ToArray(), DrawingTools.SerializeIcon(icon));
        }
    }
}
