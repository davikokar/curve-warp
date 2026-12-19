using System.Runtime.CompilerServices;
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
        int w, int h, Sampling sampling = Sampling.Bilinear, CancellationToken token = default, bool alpha=false)
    {
        token.ThrowIfCancellationRequested();
        if (w <= 0 || h <= 0) throw new ArgumentOutOfRangeException();
        double sx = (double)w/map.Width, sy = (double)h/map.Height;
        Point Scale(Point p) => new(p.X*sx,p.Y*sy);
        Triangle Raster(Triangle t) => new(Scale(t.A),Scale(t.B),Scale(t.C));
        int channels=alpha ? 4 : 3;
        if (original.Length != checked(w * h * channels) || !Enum.IsDefined(sampling))
            throw new ArgumentException("Expected packed preview samples and a supported sampler.");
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
                var pixel = output.AsSpan(channels * index, channels);
                if (src == dst || (alpha && Math.Abs(p.X-x-.5)<1e-9 && Math.Abs(p.Y-y-.5)<1e-9))
                    original.Slice(channels * index, channels).CopyTo(pixel);
                else
                    Sample(original, w, h, p, sampling, pixel);
            }
        }
        token.ThrowIfCancellationRequested();
        if (count != w * h) throw new ArithmeticException("Incomplete triangle coverage.");
        return output;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Sample<T>(ReadOnlySpan<T> rgb, int w, int h, Point p,
        Sampling mode, Span<T> pixel)
        where T : unmanaged, IEquatable<T>
    {
        double x = Math.Clamp(p.X - .5, 0, w - 1), y = Math.Clamp(p.Y - .5, 0, h - 1);
        if (mode == Sampling.Nearest)
        {
            int index = (int)(y + .5) * w + (int)(x + .5);
            rgb.Slice(pixel.Length * index, pixel.Length).CopyTo(pixel);
            return;
        }
        if (pixel.Length==4)
        {
            int left=4*((int)y*w+(int)x);
            int right=(int)x==w-1 ? left : left+4;
            int next=(int)y==h-1 ? 0 : 4*w;
            double fx=x-(int)x,fy=y-(int)y;
            AlphaSum<T> sum=default;
            sum.Add(rgb,left,(1-fx)*(1-fy));
            sum.Add(rgb,right,fx*(1-fy));
            sum.Add(rgb,left+next,(1-fx)*fy);
            sum.Add(rgb,right+next,fx*fy);
            sum.Write(pixel,1);
            return;
        }
        int a = 3 * ((int)y * w + (int)x);
        int b = (int)x == w-1 ? a : a + 3;
        int stride = (int)y == h-1 ? 0 : 3*w;
        double u = x - (int)x, v = y - (int)y;
        for (int k = 0; k < 3; k++)
        {
            double top = (1-u)*RgbSample<T>.Read(rgb[a+k]) + u*RgbSample<T>.Read(rgb[b+k]);
            double bottom = (1-u)*RgbSample<T>.Read(rgb[a+stride+k]) + u*RgbSample<T>.Read(rgb[b+stride+k]);
            pixel[k] = RgbSample<T>.Bilinear((1-v)*top + v*bottom);
        }
    }
}
