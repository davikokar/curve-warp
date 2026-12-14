using CurveWarp.Geometry;

namespace CurveWarp.Deformation;

// A session owns a fixed quadratic prior. Image-derived weights are measured
// once on the distorted original, independently of binds and target edits.
public sealed class ShapePrior
{
    internal readonly record struct Observation(Point Source, double Offset);
    internal readonly Observation[] Observations;
    internal readonly int Width, Height;
    private readonly double[]? contrast;
    internal readonly double Tension, Screen;
    public int TrackCount => Observations.Length/Strips;
    private const int Strips = 32;

    private ShapePrior(double tension = 0, double screen = 0, int width = 0, int height = 0,
        double[]? contrast = null, Observation[]? observations = null)
    {
        (Tension,Screen,Width,Height) = (tension,screen,width,height);
        this.contrast = contrast;
        Observations = observations ?? [];
    }

    public static ShapePrior Membrane { get; } = new(tension:1.0/(64*64));
    public static ShapePrior Screened { get; } = new(screen:1.0/Math.Pow(48,4));

    private static double[] Luma(int width,int height,ReadOnlySpan<byte> rgb)
    {
        if (width < Strips || height < 8 || rgb.Length != checked(width*height*3))
            throw new ArgumentException("Expected packed RGB8 image.");
        var result = new double[width*height];
        for (int i = 0; i < result.Length; i++)
            result[i] = (54*rgb[3*i]+183*rgb[3*i+1]+19*rgb[3*i+2])/256.0;
        return result;
    }

    public static ShapePrior Contrast(int width,int height,ReadOnlySpan<byte> rgb)
    {
        var luma = Luma(width,height,rgb);
        var integral = new double[checked((width+1)*(height+1))];
        for (int y = 0; y < height; y++)
        {
            double sum = 0;
            for (int x = 0; x < width; x++)
            {
                int i = x+y*width;
                double gx = x==0 ? 0 : luma[i]-luma[i-1];
                double gy = y==0 ? 0 : luma[i]-luma[i-width];
                sum += Math.Min(64,Math.Abs(gx)+Math.Abs(gy));
                int j = y*(width+1)+x+1;
                integral[j+width+1] = sum+integral[j];
            }
        }
        return new(Membrane.Tension,width:width,height:height,contrast:integral);
    }

    internal double Weight(Point center)
    {
        if (contrast==null) return 1;
        int x = (int)center.X, y = (int)center.Y;
        int a = Math.Max(0,x-12), b = Math.Min(Width,x+12);
        int c = Math.Max(0,y-12), d = Math.Min(Height,y+12);
        double At(int i,int j) => contrast[i+(Width+1)*j];
        double local = (At(b,d)-At(b,c)-At(a,d)+At(a,c))/((b-a)*(d-c));
        return Math.Clamp((4+local)/(4+contrast[^1]/(Width*Height)),.25,4);
    }

    // Narrow hypothesis: several near-horizontal edges span the image.
    // Follow signed peaks of the vertical derivative of strip means.
    public static ShapePrior HorizontalEdges(int width,int height,ReadOnlySpan<byte> rgb)
    {
        var luma = Luma(width,height,rgb);
        if (width%Strips != 0) throw new ArgumentException("Expected equal-width strips.");
        int span = width/Strips;
        var edges = new List<(double Y,int Sign)>[Strips];
        for (int k = 0; k < Strips; k++)
        {
            var row = new double[height];
            for (int y = 0; y < height; y++)
            for (int x = k*span; x < (k+1)*span; x++) row[y] += luma[y*width+x]/span;
            var g = new double[height];
            for (int y = 2; y < height-1; y++)
                g[y] = (row[y]+row[y+1]-row[y-1]-row[y-2])*.5;
            edges[k] = new();
            for (int y = 3; y < height-2; y++)
            {
                double a = Math.Abs(g[y-1]), b = Math.Abs(g[y]), c = Math.Abs(g[y+1]);
                if (b < 10 || b <= a || b < c) continue;
                edges[k].Add((y+.5*(c-a)/(2*b-a-c),Math.Sign(g[y])));
            }
        }
        var observations = new List<Observation>();
        var used = new HashSet<double>();
        foreach (var start in edges[0])
        {
            var ys = new double[Strips];
            ys[0] = start.Y;
            int k = 1;
            for (; k < Strips; k++)
            {
                double distance = .22*span;
                foreach (var (y,sign) in edges[k])
                {
                    double delta = Math.Abs(y-ys[k-1]);
                    if (sign != start.Sign || delta >= distance) continue;
                    distance = delta;
                    ys[k] = y;
                }
                if (ys[k]==0) break;
            }
            if (k != Strips || used.Contains(ys[^1])) continue;
            double roughness = 0;
            for (int i = 1; i < Strips-1; i++)
                roughness += Math.Pow(ys[i-1]-2*ys[i]+ys[i+1],2);
            if (roughness > (Strips-2)*.8*.8) continue;
            used.Add(ys[^1]);
            // Extrapolate the two end positions by half a strip. Retain
            // the original tilt of each chord.
            double left = ys[0]+(ys[0]-ys[2])*.25;
            double right = ys[^1]+(ys[^1]-ys[^3])*.25;
            for (int i = 0; i < Strips; i++)
            {
                double t = (i+.5)/Strips;
                observations.Add(new(new(t*width,ys[i]),left+(right-left)*t-ys[i]));
            }
        }
        return new(width:width,height:height,
            observations:observations.Count >= 3*Strips ? observations.ToArray() : []);
    }
}
