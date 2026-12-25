using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Klocman.Tools
{
    internal static class DrawingTools
    {
#nullable enable
        public static Icon? GetIconFromEntryExe() => TryExtractAssociatedIcon(Environment.ProcessPath);

        public static Icon? TryExtractAssociatedIcon(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            try { return Icon.ExtractAssociatedIcon(path); }
            catch (Exception ex) when (ExternalFailure.Deployment(ex) || ex is ExternalException)
            {
                Trace.WriteLine(ex);
                return null;
            }
        }

        public static Icon CreateOwnedIconFromHandle(IntPtr handle)
        {
            if (handle == IntPtr.Zero)
                throw new ArgumentException("Icon handle must not be zero", nameof(handle));

            try
            {
                using (var temporaryIcon = Icon.FromHandle(handle))
                {
                    return (Icon)temporaryIcon.Clone();
                }
            }
            finally
            {
                _ = DestroyIcon(handle);
            }
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static byte[] SerializeIcon(Icon icon)
        {
            ArgumentNullException.ThrowIfNull(icon);
            using var stream = new MemoryStream();
            try
            {
                icon.Save(stream);
                if (!IsSingleBitmapFrame(stream)) return stream.ToArray();
            }
            catch (COMException error) when (error.HResult == unchecked((int)0x80030009))
            {
            }

            stream.SetLength(0);
            using var bitmap = icon.ToBitmap();
            WritePngIcon(bitmap, stream);
            return stream.ToArray();
        }

        private static bool IsSingleBitmapFrame(MemoryStream stream)
        {
            var ico = stream.GetBuffer().AsSpan(0, checked((int)stream.Length));
            if (ico.Length < 22 || BinaryPrimitives.ReadUInt16LittleEndian(ico[4..]) != 1) return false;
            var offset = BinaryPrimitives.ReadInt32LittleEndian(ico[18..]);
            return offset >= 22 && offset < ico.Length && ico[offset] != 0x89;
        }

        public static Icon IconFromImage(Image img)
        {
            using var stream = new MemoryStream();
            WritePngIcon(img, stream);
            stream.Position = 0;
            return new Icon(stream);
        }

        private static void WritePngIcon(Image image, MemoryStream stream)
        {
            using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)1);

            writer.Write((byte)(image.Width >= 256 ? 0 : image.Width));
            writer.Write((byte)(image.Height >= 256 ? 0 : image.Height));
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            var sizeOffset = stream.Position;
            writer.Write(0);
            var imageOffset = checked((int)stream.Position + sizeof(int));
            writer.Write(imageOffset);
            image.Save(stream, ImageFormat.Png);
            stream.Position = sizeOffset;
            writer.Write(checked((int)stream.Length - imageOffset));
        }
    }
}
