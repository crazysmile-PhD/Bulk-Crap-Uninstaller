/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;

namespace Klocman.Tools
{
    public static class DrawingTools
    {

#nullable enable
        public static Icon? TryExtractAssociatedIcon(string? path)
        {
            if (path != null && File.Exists(path))
            {
                try
                {
                    return ExtractAssociatedIcon(path);
                }
                catch (Exception ex)
                {
                    Debug.Fail(ex.Message);
                }
            }
            return null;
        }
#nullable restore








        public static Icon ExtractAssociatedIcon(string filePath)
        {
            if (filePath == null)
                throw new ArgumentNullException(nameof(filePath));

            Uri uri;

            try
            {
                uri = new Uri(filePath);
            }
            catch (UriFormatException)
            {
                filePath = Path.GetFullPath(filePath);
                uri = new Uri(filePath);
            }

            if (uri.IsFile)
            {
                if (!File.Exists(filePath))
                    throw new FileNotFoundException(filePath);

                var iconPath = new StringBuilder(260);
                iconPath.Append(filePath);
                
                var index = 0;
                var handle = SafeNativeMethods.ExtractAssociatedIcon(new HandleRef(null, IntPtr.Zero), iconPath, ref index);
                if (handle != IntPtr.Zero)
                    return CreateOwnedIconFromHandle(handle);
            }
            return null;
        }




        /// <summary>Clone an owned HICON and release it. Never pass shared handles such as SystemIcons.</summary>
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
                SafeNativeMethods.DestroyIcon(handle);
            }
        }









        [SuppressUnmanagedCodeSecurity]
        internal static class SafeNativeMethods
        {
            [DllImport("shell32.dll", EntryPoint = "ExtractAssociatedIcon", CharSet = CharSet.Auto)]
            internal static extern IntPtr ExtractAssociatedIcon(HandleRef hInst, StringBuilder iconPath, ref int index);

            [DllImport("user32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            internal static extern bool DestroyIcon(IntPtr hIcon);
        }

        public static Color ColorLerp(Color from, Color to, float ratio)
        {
            var aDiff = to.A - from.A;
            var rDiff = to.R - from.R;
            var gDiff = to.G - from.G;
            var bDiff = to.B - from.B;

            return Color.FromArgb((byte)(from.A + ratio * aDiff), (byte)(from.R + ratio * rDiff),
                (byte)(from.G + ratio * gDiff), (byte)(from.B + ratio * bDiff));
        }


        public static Bitmap ResizeBitmap(Image sourceBmp, int newWidth, int newHeight)
        {
            var result = new Bitmap(newWidth, newHeight);
            using (var g = Graphics.FromImage(result))
            {
                g.SmoothingMode = SmoothingMode.HighSpeed;
                g.CompositingQuality = CompositingQuality.HighSpeed;
                g.DrawImage(sourceBmp, 0, 0, newWidth, newHeight);
            }
            return result;
        }

        public static byte[] SerializeIcon(Icon icon)
        {
            using var stream = new MemoryStream();
            try
            {
                // Preserve the original ICO bytes, including other resolutions, when available.
                icon.Save(stream);
            }
            catch (COMException error) when (error.HResult == unchecked((int)0x80030009)) // STG_E_INVALIDPOINTER
            {
                // Some OLE implementations cannot save an HICON even when it can still be drawn.
                // Discard any partial output before writing a single PNG-backed ICO image.
                stream.SetLength(0);
                using var bitmap = icon.ToBitmap();
                WritePngIcon(bitmap, stream);
            }
            return stream.ToArray();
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
            writer.Write((ushort)1); // ICO
            writer.Write((ushort)1); // one image

            // A zero dimension in an ICO directory entry represents 256 pixels.
            writer.Write((byte)(image.Width >= 256 ? 0 : image.Width));
            writer.Write((byte)(image.Height >= 256 ? 0 : image.Height));
            writer.Write((ushort)0); // palette size and reserved byte
            writer.Write((ushort)0); // planes
            writer.Write((ushort)0); // bit depth is encoded in the PNG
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
