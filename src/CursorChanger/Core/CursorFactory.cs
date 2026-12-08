using System;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RobloxCursorChanger.Core
{
    /// <summary>
    /// Turns a picture into a real Windows cursor, pixel for pixel, with the hot spot in the middle
    /// (Roblox centres cursor pictures on the mouse). Used by the "Try it" area.
    /// </summary>
    public static class CursorFactory
    {
        /// <summary>Windows cursors can be at most 256 pixels wide and tall.</summary>
        public const int MaxSide = 256;

        public static Cursor FromBitmap(BitmapSource src)
        {
            using (var ms = new MemoryStream(ToCur(src)))
                return new Cursor(ms);
        }

        /// <summary>The picture as the bytes of a .cur file.</summary>
        public static byte[] ToCur(BitmapSource src)
        {
            if (src.PixelWidth > MaxSide || src.PixelHeight > MaxSide)
                src = ImageTools.Render(src, MaxSide, 1.0);
            var bgra = src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);

            int maskStride = (w + 31) / 32 * 4;
            int imageBytes = 40 + px.Length + maskStride * h;
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                // ICONDIR (type 2 = cursor) and its one entry
                bw.Write((ushort)0); bw.Write((ushort)2); bw.Write((ushort)1);
                bw.Write((byte)(w >= 256 ? 0 : w)); bw.Write((byte)(h >= 256 ? 0 : h));
                bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((ushort)(w / 2)); bw.Write((ushort)(h / 2));     // hot spot
                bw.Write(imageBytes); bw.Write(22);
                // BITMAPINFOHEADER: height is doubled for the colour + mask pair
                bw.Write(40); bw.Write(w); bw.Write(h * 2); bw.Write((ushort)1); bw.Write((ushort)32);
                bw.Write(0); bw.Write(px.Length + maskStride * h); bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
                // colour rows, bottom up
                for (int y = h - 1; y >= 0; y--) bw.Write(px, y * stride, stride);
                // AND mask: all zero, the alpha channel does the work
                bw.Write(new byte[maskStride * h]);
                bw.Flush();
                return ms.ToArray();
            }
        }
    }
}
