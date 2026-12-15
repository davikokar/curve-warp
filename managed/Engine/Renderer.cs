using CurveWarp.Deformation;
using CurveWarp.Geometry;

namespace CurveWarp.Imaging;

public enum Sampling { Nearest, Bilinear }

public static class Renderer
{
    // Tightly packed RGB8. Pixel centers are half-integers in image space.
    public static byte[] Render(Mapping map, ReadOnlySpan<byte> original,
        Sampling sampling = Sampling.Bilinear, CancellationToken token = default)
        => RenderPreview(map,original,map.Width,map.Height,sampling,token);

    public static byte[] RenderPreview(Mapping map, ReadOnlySpan<byte> original,
        int w, int h, Sampling sampling = Sampling.Bilinear, CancellationToken token = default,
        int padding = 0)
    {
        token.ThrowIfCancellationRequested();
        if (w <= 0 || h <= 0) throw new ArgumentOutOfRangeException();
        // Rasterize only the original photo rectangle. Outside samples use
        // the same clamped edge rule as any other bilinear lookup.
        if (padding<0 || 2L*padding>=Math.Min(map.Width,map.Height))
            throw new ArgumentOutOfRangeException(nameof(padding));
        double sx = (double)w/(map.Width-2*padding), sy = (double)h/(map.Height-2*padding);
        Point Scale(Point p) => new((p.X-padding)*sx,(p.Y-padding)*sy);
        Triangle Raster(Triangle t) => new(Scale(t.A),Scale(t.B),Scale(t.C));
        if (original.Length != checked(w * h * 3) || !Enum.IsDefined(sampling))
            throw new ArgumentException("Expected RGB8 and a supported sampler.");
        if (map.Identity) return original.ToArray();
        byte[] output = new byte[original.Length];
        // Deterministic first owner for shared edges. Also detect coverage holes.
        var written = new bool[w * h];
        int count = 0;
        foreach (var (source, destination) in map.Triangles())
        {
            var src = Raster(source);
            var dst = Raster(destination);
            token.ThrowIfCancellationRequested();
            int left = Math.Max(0, (int)Math.Min(dst.A.X, Math.Min(dst.B.X, dst.C.X)));
            int top = Math.Max(0, (int)Math.Min(dst.A.Y, Math.Min(dst.B.Y, dst.C.Y)));
            int right = Math.Min(w-1, (int)Math.Max(dst.A.X, Math.Max(dst.B.X, dst.C.X)));
            int bottom = Math.Min(h-1, (int)Math.Max(dst.A.Y, Math.Max(dst.B.Y, dst.C.Y)));
            for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            {
                int index = y * w + x;
                if (written[index]) continue;
                var (u, v) = dst.Coordinates(new(x + .5, y + .5));
                const double epsilon = 1e-10;
                if (u < -epsilon || v < -epsilon || u + v > 1 + epsilon) continue;
                written[index] = true;
                count++;
                Point p = src.At(u, v);
                var pixel = output.AsSpan(3 * index, 3);
                if (src == dst)
                    original.Slice(3 * index, 3).CopyTo(pixel);
                else
                    Sample(original, w, h, p, sampling, pixel);
            }
        }
        token.ThrowIfCancellationRequested();
        if (count != w * h) throw new ArithmeticException("Incomplete triangle coverage.");
        return output;
    }

    internal static void Sample(ReadOnlySpan<byte> rgb, int w, int h, Point p,
        Sampling mode, Span<byte> pixel)
    {
        double x = Math.Clamp(p.X - .5, 0, w - 1), y = Math.Clamp(p.Y - .5, 0, h - 1);
        if (mode == Sampling.Nearest)
        {
            int index = (int)(y + .5) * w + (int)(x + .5);
            rgb.Slice(3 * index, 3).CopyTo(pixel);
            return;
        }
        int a = 3 * ((int)y * w + (int)x);
        int b = (int)x == w-1 ? a : a + 3;
        int stride = (int)y == h-1 ? 0 : 3*w;
        double u = x - (int)x, v = y - (int)y;
        for (int k = 0; k < 3; k++)
        {
            double top = (1-u)*rgb[a+k] + u*rgb[b+k];
            double bottom = (1-u)*rgb[a+stride+k] + u*rgb[b+stride+k];
            pixel[k] = (byte)Math.Round((1-v)*top + v*bottom);
        }
    }
}
