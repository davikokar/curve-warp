using CurveWarp.Geometry;
using CurveWarp.Numerics;

namespace CurveWarp.Deformation;

// One immutable source layout per factor. Targets follow caller sample order.
public sealed class PreparedWarp
{
    private readonly Grid grid;
    private readonly Point[] sources;
    private readonly int[] slots;
    private readonly SystemMatrix system;
    private readonly ISparseMatrix matrix;
    private readonly IFactor factor;
    private readonly object gate = new();

    public PreparedWarp(int width, int height, int step, ReadOnlySpan<Point> samples)
    {
        grid = new Grid(width, height, step);
        sources = samples.ToArray();
        slots = new int[sources.Length];
        var rows = new List<Weight[]>();
        var seen = new Dictionary<Point, int>();
        foreach (int j in Enumerable.Range(0, sources.Length)
                     .OrderBy(i => sources[i].X).ThenBy(i => sources[i].Y))
        {
            Point p = sources[j];
            if (seen.TryGetValue(p, out int slot))
            {
                slots[j] = slot;
                continue;
            }
            var face = grid.Locate(p);
            var (u, v) = grid.Source(face).Coordinates(p);
            Weight[] weights = [new(grid.FreeIndex(face.A), 1-u-v),
                new(grid.FreeIndex(face.B), u), new(grid.FreeIndex(face.C), v)];
            var row = weights.Where(w => w.Vertex >= 0 && w.Value != 0).ToArray();
            slots[j] = seen[p] = row.Length == 0 ? -1 : rows.Count;
            if (row.Length > 0) rows.Add(row);
        }
        system = new(grid.Columns - 2, grid.Rows - 2, rows.ToArray());
        matrix = new CSparseAdapter(system);
        factor = matrix.Factor(ata: true);
    }

    public Mapping Solve(ReadOnlySpan<Point> targets, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (targets.Length != sources.Length) throw new ArgumentException("Target count changed.");
        double[] x = new double[system.Size], y = new double[system.Size];
        var set = new bool[system.Size];
        for (int j = 0; j < sources.Length; j++)
        {
            Point d = targets[j] - sources[j];
            if (!double.IsFinite(d.Length)) throw new ArgumentException("Invalid target.");
            if (slots[j] < 0)
            {
                if (d != default) throw new ArgumentException("Fixed border conflict.");
                continue;
            }
            int i = system.Free + slots[j];
            if (set[i] && (d.X != x[i] || d.Y != y[i]))
                throw new ArgumentException("Coincident targets disagree.");
            (x[i], y[i], set[i]) = (d.X, d.Y, true);
        }
        double[] dx = new double[system.Size], dy = new double[system.Size];
        lock (gate)
        {
            token.ThrowIfCancellationRequested();
            factor.Solve(x, dx);
            token.ThrowIfCancellationRequested();
            factor.Solve(y, dy);
        }
        token.ThrowIfCancellationRequested();
        matrix.Check(x, dx, out _);
        matrix.Check(y, dy, out _);
        var map = new Mapping(grid, dx, dy);
        for (int j = 0; j < sources.Length; j++)
            if (!((map.Forward(sources[j]) - targets[j]).Length <= 1e-7))
                throw new ArithmeticException("Hard constraint failed.");
        return map;
    }
}

public sealed class Mapping
{
    private readonly Point[] vertices;
    private readonly IMesh grid;
    private readonly Lazy<InverseIndex> inverse;
    internal int VertexCount => vertices.Length;
    // Upper bound on the Lipschitz constant of F - I, in image coordinates.
    internal double DisplacementSlope { get; }
    public int Width => grid.Width;
    public int Height => grid.Height;
    public double MinimumAreaRatio { get; } = double.PositiveInfinity;
    public double MaximumAreaRatio { get; }
    public bool Identity { get; } = true;

    internal Mapping(Grid grid, double[] dx, double[] dy) : this(grid, i =>
    {
        int k = grid.FreeIndex(i);
        return k < 0 ? default : new Point(dx[k], dy[k]);
    }) { }

    internal Mapping(IMesh grid, Func<int,Point> displacement)
    {
        this.grid = grid;
        inverse = new(() => new InverseIndex(this));
        vertices = new Point[grid.Count];
        for (int i = 0; i < vertices.Length; i++)
        {
            Point d = displacement(i);
            if (d != default) Identity = false;
            vertices[i] = grid.Vertex(i) + d;
        }
        foreach (var face in grid.Faces())
        {
            var source = grid.Source(face);
            double area = source.Area2;
            if (!(area > 0)) throw new ArithmeticException("Invalid source triangle.");
            var dest = Destination(face);
            double ratio = dest.Area2 / area;
            if (!double.IsFinite(ratio) || ratio <= 1e-6)
                throw new ArithmeticException($"Foldover or collapse, area ratio {ratio}");
            MinimumAreaRatio = Math.Min(MinimumAreaRatio, ratio);
            MaximumAreaRatio = Math.Max(MaximumAreaRatio, ratio);
            var u = source.B-source.A;
            var v = source.C-source.A;
            var du = dest.B-dest.A-u;
            var dv = dest.C-dest.A-v;
            var x = (du*v.Y-dv*u.Y)*(1/area);
            var y = (dv*u.X-du*v.X)*(1/area);
            // Largest singular value of the two-column displacement gradient.
            double norm = .5*(double.Hypot(x.X+y.Y,x.Y-y.X)+double.Hypot(x.X-y.Y,x.Y+y.X));
            DisplacementSlope = Math.Max(DisplacementSlope,norm);
        }
    }

    // On one common triangle both maps are affine. The residual restricted
    // to a cubic then lies in the convex hull of its four control residuals.
    internal double HullBound(Mapping? reference,bool preview,Point sourceMidpoint,
        Cubic input,Cubic diff)
    {
        if (reference != null && reference.grid != grid) return double.PositiveInfinity;
        var face = grid.Locate(sourceMidpoint);
        var source = grid.Source(face);
        var before = reference?.Destination(face) ?? source;
        var after = Destination(face);
        var domain = preview ? before : source;
        double Control(Point p,Point offset)
        {
            var (u,v) = domain.Coordinates(p);
            if (u < 0 || v < 0 || u+v > 1) return double.PositiveInfinity;
            return (after.At(u,v)-before.At(u,v)+offset).Length;
        }
        return Math.Max(Math.Max(Control(input.A,diff.A),Control(input.D,diff.D)),
            Math.Max(Control(input.B,diff.B),Control(input.C,diff.C)));
    }

    public Point Inverse(Point p)
    {
        if (!(p.X >= 0 && p.Y >= 0 && p.X <= Width && p.Y <= Height))
            throw new ArgumentOutOfRangeException(nameof(p));
        if (Identity || p.X == 0 || p.X == Width || p.Y == 0 || p.Y == Height) return p;
        return inverse.Value.Find(p);
    }

    // Reject traces on extrapolated edge pixels. The spectral norm of an
    // inverse 2D Jacobian is its forward norm divided by its determinant.
    public void CheckInverseInset(Cubic trace,int inset,CancellationToken token)
    {
        double stretch=(1+DisplacementSlope)/MinimumAreaRatio;
        void Check(Cubic part,int depth)
        {
            token.ThrowIfCancellationRequested();
            var mid=part.At(.5);
            var p=Inverse(mid);
            double clearance=Math.Min(Math.Min(p.X,Width-p.X),Math.Min(p.Y,Height-p.Y))-inset;
            if (clearance>=part.Radius(mid)*stretch) return;
            if (clearance<0 || depth>=16)
                throw new ArgumentException("Trace inside the original photo, away from extended edges.");
            var (a,b)=part.Split();
            Check(a,depth+1);
            Check(b,depth+1);
        }
        Check(trace,0);
    }

    private Triangle Destination(Face f) => new(vertices[f.A], vertices[f.B], vertices[f.C]);

    // Three non-collinear stationary points determine an affine map. A curved
    // arc inside a face therefore fixes its vertices. Use those well-conditioned
    // equations directly instead of almost coincident samples on a short arc.
    internal void PinCurvedTrace(Cubic curve,Dictionary<Point,Point> pins,CancellationToken token)
    {
        foreach (var f in grid.Faces())
        {
            token.ThrowIfCancellationRequested();
            if (!Touches(Destination(f),curve,0)) continue;
            pins[grid.Vertex(f.A)]=vertices[f.A];
            pins[grid.Vertex(f.B)]=vertices[f.B];
            pins[grid.Vertex(f.C)]=vertices[f.C];
        }

        static bool Touches(Triangle face,Cubic c,int depth)
        {
            var (a,b)=face.Coordinates(c.A);
            var (d,e)=face.Coordinates(c.B);
            var (g,h)=face.Coordinates(c.C);
            var (j,k)=face.Coordinates(c.D);
            if ((a<0 && d<0 && g<0 && j<0) || (b<0 && e<0 && h<0 && k<0) ||
                (a+b>1 && d+e>1 && g+h>1 && j+k>1)) return false;
            if (depth>=20 || (a>=0 && b>=0 && a+b<=1) || (j>=0 && k>=0 && j+k<=1)) return true;
            var (left,right)=c.Split();
            return Touches(face,left,depth+1) || Touches(face,right,depth+1);
        }
    }

    internal List<Point> ChordCuts(Point start,Point end,CancellationToken token)
    {
        var cuts=new List<Point>{start,end};
        var chord=end-start;
        foreach (var f in grid.Faces())
        {
            token.ThrowIfCancellationRequested();
            Crossings(f.A,f.B);
            Crossings(f.B,f.C);
            Crossings(f.C,f.A);
        }
        return cuts;

        void Crossings(int first,int second)
        {
            // Each interior edge occurs twice in opposite directions.
            if (first>=second) return;
            var a=vertices[first];
            var edge=vertices[second]-a;
            double before=Point.Cross(edge,start-a), after=Point.Cross(edge,end-a);
            if (before*after>=0) return;
            double u=Point.Cross(chord,a-start)/(after-before);
            if (u>=-1e-12 && u<=1+1e-12)
                cuts.Add(u<=1e-12 ? a : u>=1-1e-12 ? vertices[second] : a+edge*u);
        }
    }

    internal IEnumerable<(Triangle Source, Triangle Destination)> Triangles()
    {
        foreach (var face in grid.Faces()) yield return (grid.Source(face), Destination(face));
    }

    public Point Forward(Point p)
    {
        var face = grid.Locate(p);
        if (Identity || p.X == 0 || p.X == Width || p.Y == 0 || p.Y == Height) return p;
        var (u, v) = grid.Source(face).Coordinates(p);
        return Destination(face).At(u, v);
    }
}
