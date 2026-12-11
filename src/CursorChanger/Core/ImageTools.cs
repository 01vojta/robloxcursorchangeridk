using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RobloxCursorChanger.Core
{
    public static class ImageTools
    {
        /// <summary>Loads a picture fully into memory so the file is never locked.</summary>
        public static BitmapSource Load(string path)
        {
            using (var fs = File.OpenRead(path))
                return Load(fs);
        }

        public static BitmapSource Load(Stream stream)
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bi.StreamSource = stream;
            bi.EndInit();
            bi.Freeze();
            var bgra = new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0);
            bgra.Freeze();
            return bgra;
        }

        /// <summary>
        /// Fits the picture into a square canvas of <paramref name="size"/> pixels, filling
        /// <paramref name="scale"/> (0.1-1) of it and centred, because Roblox centres cursor images on the mouse.
        /// Size 0 keeps the picture as it is.
        /// </summary>
        public static BitmapSource Render(BitmapSource src, int size, double scale)
        {
            if (size <= 0) return src;
            scale = Math.Max(0.1, Math.Min(1.0, scale));
            double box = size * scale;
            double f = Math.Min(box / src.PixelWidth, box / src.PixelHeight);
            double w = src.PixelWidth * f, h = src.PixelHeight * f;
            var rect = new Rect((size - w) / 2, (size - h) / 2, w, h);

            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen())
                dc.DrawImage(src, rect);

            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        /// <summary>The smallest rectangle holding every pixel that isn't (almost) fully transparent.</summary>
        public static Int32Rect VisibleBounds(BitmapSource src, byte minAlpha = 12)
        {
            var bgra = src.Format == PixelFormats.Bgra32 || src.Format == PixelFormats.Pbgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    if (px[row + x * 4 + 3] < minAlpha) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            return maxX < 0 ? new Int32Rect(0, 0, w, h) : new Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        /// <summary>Cuts away the empty space around the visible pixels (keeping a little margin), so small icons read well.</summary>
        public static BitmapSource TrimToVisible(BitmapSource src, int margin)
        {
            var r = VisibleBounds(src);
            int x = Math.Max(0, r.X - margin), y = Math.Max(0, r.Y - margin);
            int w = Math.Min(src.PixelWidth - x, r.Width + margin * 2), h = Math.Min(src.PixelHeight - y, r.Height + margin * 2);
            if (w <= 0 || h <= 0) return src;
            var cropped = new CroppedBitmap(src, new Int32Rect(x, y, w, h));
            cropped.Freeze();
            return cropped;
        }

        public static byte[] EncodePng(BitmapSource src)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(src));
            using (var ms = new MemoryStream())
            {
                enc.Save(ms);
                return ms.ToArray();
            }
        }

        public static bool LooksLikeImage(byte[] data) =>
            data != null && data.Length > 8 &&
            ((data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47) ||   // PNG
             (data[0] == 0xFF && data[1] == 0xD8) ||                                         // JPEG
             (data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46));                       // GIF
    }
}
