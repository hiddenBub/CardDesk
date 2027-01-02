using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace CardDesk;

/// <summary>
/// Captures a live window surface for the destination face of a card flip and
/// checks whether it contains painted content (not a uniform white/black sheet).
/// PrintWindow with PW_RENDERFULLCONTENT works for parked DWM/Chromium/Qt
/// surfaces, which ordinary BitBlt cannot read while another window covers them.
/// </summary>
internal static class WindowSurfaceSnapshot
{
    private const uint PwRenderFullContent = 0x00000002;

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    public static bool TryCapture(IntPtr hwnd, out BitmapSource? image, out bool hasContent)
    {
        image = null;
        hasContent = false;
        if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)
            || !Native.GetWindowRect(hwnd, out var rect)
            || rect.Width < 80 || rect.Height < 80)
        {
            return false;
        }
        try
        {
            using var bitmap = new Bitmap(rect.Width, rect.Height, PixelFormat.Format24bppRgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                var hdc = graphics.GetHdc();
                bool captured;
                try
                {
                    captured = PrintWindow(hwnd, hdc, PwRenderFullContent);
                }
                finally
                {
                    graphics.ReleaseHdc(hdc);
                }
                if (!captured) return false;
            }
            hasContent = HasVisualContent(bitmap);
            var hBitmap = bitmap.GetHbitmap();
            try
            {
                var source = Imaging.CreateBitmapSourceFromHBitmap(
                    hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                image = source;
                return true;
            }
            finally
            {
                Native.DeleteObject(hBitmap);
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool HasVisualContent(Bitmap bitmap)
    {
        // A blank Chromium/WebView/Qt surface is a near-uniform white/black/gray
        // rectangle. Sample a grid so the check stays cheap enough to poll.
        var colors = new HashSet<int>();
        double sum = 0, sumSquares = 0;
        var count = 0;
        // Ignore the outer frame and the title strip: a window can still show
        // its titlebar while its whole content area is blank white (the exact
        // WebView2 reload state after an offscreen park). Including the title
        // strip made such blank surfaces look like real content.
        var left = Math.Max(0, bitmap.Width * 6 / 100);
        var right = Math.Max(left + 1, bitmap.Width - bitmap.Width * 6 / 100);
        var top = Math.Max(0, bitmap.Height * 10 / 100);
        var bottom = Math.Max(top + 1, bitmap.Height - bitmap.Height * 2 / 100);
        var stepX = Math.Max(1, (right - left) / 16);
        var stepY = Math.Max(1, (bottom - top) / 24);
        for (var y = top + stepY / 2; y < bottom; y += stepY)
        {
            for (var x = left + stepX / 2; x < right; x += stepX)
            {
                var color = bitmap.GetPixel(x, y);
                var luminance = 0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B;
                sum += luminance;
                sumSquares += luminance * luminance;
                count++;
                colors.Add(((color.R >> 4) << 8) | ((color.G >> 4) << 4) | (color.B >> 4));
            }
        }
        if (count == 0) return false;
        var mean = sum / count;
        var variance = Math.Max(0, sumSquares / count - mean * mean);
        return colors.Count >= 3 && variance >= 12;
    }
}
