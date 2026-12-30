using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace PetBackgroundCleanup;

/// <summary>
/// Converts the opaque white-checkered AI preview PNGs into transparent
/// cut-outs. The figure has a strong dark outline and saturated interior; only
/// the near-white background connected to the image boundary is removed, so
/// pale skin/hair highlights inside the silhouette are preserved.
/// </summary>
internal static class Program
{
    private const int N = 1536;
    private const int Threshold = 232;

    private static int Main(string[] args)
    {
        if (args.Length != 2 || !Directory.Exists(args[1])) return 2;
        var root = args[0];
        Directory.CreateDirectory(args[1]);
        foreach (var side in new[] { "top", "left", "right", "bottom" })
        {
            var source = Path.GetFullPath(Path.Combine(root, side + ".png"));
            if (!File.Exists(source)) continue;
            var original = LoadPixels(source, out var unwrap);
            var mask = new bool[N * N];
            var queue = new Queue<int>();
            void Enqueue(int x, int y)
            {
                if (x < 0 || y < 0 || x >= N || y >= N) return;
                var i = y * N + x;
                if (mask[i]) return;
                var c = original[i];
                var max = Math.Max(c.R, Math.Max(c.G, c.B));
                var min = Math.Min(c.R, Math.Min(c.G, c.B));
                if (min < Threshold || max - min > 18) return;
                mask[i] = true;
                queue.Enqueue(i);
            }
            for (var i = 0; i < N; i++)
            {
                Enqueue(i, 0); Enqueue(i, N - 1);
                Enqueue(0, i); Enqueue(N - 1, i);
            }
            while (queue.Count > 0)
            {
                var p = queue.Dequeue();
                var x = p % N; var y = p / N;
                Enqueue(x - 1, y); Enqueue(x + 1, y); Enqueue(x, y - 1); Enqueue(x, y + 1);
            }
            // Include the white sticker outline in the cut-out (the source has
            // a white border around the character). Only remove the large
            // connected checkerboard. A light anti-alias fringe is made
            // translucent by softening alpha over the boundary band.
            var alpha = new byte[N * N];
            for (var i = 0; i < alpha.Length; i++) alpha[i] = mask[i] ? (byte)0 : (byte)255;
            for (var y = 1; y < N - 1; y++)
            for (var x = 1; x < N - 1; x++)
            {
                var i = y * N + x;
                if (mask[i]) continue;
                var adj = mask[i - 1] || mask[i + 1] || mask[i - N] || mask[i + N]
                    || mask[i - N - 1] || mask[i - N + 1] || mask[i + N - 1] || mask[i + N + 1];
                if (!adj) continue;
                var c = original[i];
                var brightness = (c.R + c.G + c.B) / 3;
                if (brightness > 205 && Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)) < 28)
                    alpha[i] = (byte)Math.Clamp((240 - brightness) * 3.0, 0, 170);
            }
            var dest = Path.Combine(args[1], side + ".png");
            Save(dest, original, alpha, unwrap);
            Console.WriteLine($"{side}: {dest}");
        }
        return 0;
    }

    private static Rgb[] LoadPixels(string path, out Func<Rgb[], Bitmap> unwrap)
    {
        using var bitmap = new Bitmap(path);
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[N * N * 4];
            for (var y = 0; y < N; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, bytes, y * N * 4, N * 4);
            var pixels = new Rgb[N * N];
            for (var i = 0; i < pixels.Length; i++)
                pixels[i] = new Rgb(bytes[i * 4 + 2], bytes[i * 4 + 1], bytes[i * 4]);
            if (bitmap.Width != N || bitmap.Height != N) throw new InvalidOperationException("expected 1536x1536");
            unwrap = _ => throw new NotSupportedException();
            return pixels;
        }
        finally { bitmap.UnlockBits(data); }
    }

    private static void Save(string path, Rgb[] pixels, byte[] alpha, Func<Rgb[], Bitmap> _)
    {
        using var outBitmap = new Bitmap(N, N, PixelFormat.Format32bppArgb);
        var data = outBitmap.LockBits(new Rectangle(0, 0, N, N), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            var row = new byte[N * 4];
            for (var y = 0; y < N; y++)
            {
                for (var x = 0; x < N; x++)
                {
                    var i = y * N + x; var c = pixels[i];
                    row[x * 4] = c.B; row[x * 4 + 1] = c.G; row[x * 4 + 2] = c.R; row[x * 4 + 3] = alpha[i];
                }
                Marshal.Copy(row, 0, data.Scan0 + y * data.Stride, row.Length);
            }
        }
        finally { outBitmap.UnlockBits(data); }
        outBitmap.Save(path, ImageFormat.Png);
    }

    private readonly record struct Rgb(byte R, byte G, byte B);
}
