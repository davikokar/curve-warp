using CurveWarp.Geometry;

namespace CurveWarp.Deformation;

// Index one accepted map. Fixed perimeter and positive area guarantee a
// one-to-one piecewise affine map. Shared-edge hits must agree at binding.
internal sealed class InverseIndex
{
    private readonly int cell;
    private readonly int columns, rows;
    private readonly List<int>[] bins;
    private readonly Entry[] faces;

    private readonly record struct Entry(Point Origin, Point U, Point V, Triangle Source)
    {
        public static Entry Create(Triangle source, Triangle dest)
        {
            var b = dest.B-dest.A;
            var c = dest.C-dest.A;
            double inv = 1/dest.Area2;
            return new(dest.A,new(c.Y*inv,-c.X*inv),new(-b.Y*inv,b.X*inv),source);
        }

        public bool TryMap(Point p, out Point result)
        {
            var a = p-Origin;
            double u = U.X*a.X+U.Y*a.Y;
            double v = V.X*a.X+V.Y*a.Y;
            if (u < -1e-10 || v < -1e-10 || u+v > 1+1e-10)
            {
                result = default;
                return false;
            }
            result = Source.At(u,v);
            return true;
        }
    }

    private int X(double x) => Math.Clamp((int)x/cell,0,columns-1);
    private int Y(double y) => Math.Clamp((int)y/cell,0,rows-1);

    public InverseIndex(Mapping map)
    {
        cell = Math.Max(2,(int)Math.Round(Math.Sqrt((double)map.Width*map.Height/map.VertexCount)));
        columns = (map.Width-1)/cell+1;
        rows = (map.Height-1)/cell+1;
        bins = new List<int>[checked(columns*rows)];
        var entries = new List<Entry>();
        foreach (var (source,d) in map.Triangles())
        {
            int left = X(Math.Min(d.A.X,Math.Min(d.B.X,d.C.X)));
            int right = X(Math.Max(d.A.X,Math.Max(d.B.X,d.C.X)));
            int top = Y(Math.Min(d.A.Y,Math.Min(d.B.Y,d.C.Y)));
            int bottom = Y(Math.Max(d.A.Y,Math.Max(d.B.Y,d.C.Y)));
            for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
                (bins[y*columns+x] ??= new List<int>()).Add(entries.Count);
            entries.Add(Entry.Create(source,d));
        }
        faces = entries.ToArray();
    }

    public Point Find(Point p)
    {
        var candidates = bins[Y(p.Y)*columns+X(p.X)];
        Point? result = null;
        if (candidates != null)
        foreach (int i in candidates)
        {
            if (!faces[i].TryMap(p,out var source)) continue;
            if (result is Point prior && (prior-source).Length > 1e-7)
                throw new ArithmeticException("Ambiguous inverse mapping.");
            result = source;
        }
        return result ?? throw new ArithmeticException("No inverse triangle.");
    }
}
