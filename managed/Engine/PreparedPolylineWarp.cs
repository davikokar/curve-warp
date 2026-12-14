using CurveWarp.Geometry;
using CurveWarp.Numerics;

namespace CurveWarp.Deformation;

// Piecewise linear correspondence with immutable source and protection traces.
// Target vertices retain the source ordering and segment parameters.
public sealed class PreparedPolylineWarp
{
    private const double Tolerance = 1e-9;
    internal readonly record struct Segment(int Curve, int Start, Point A, Point B)
    {
        public Point At(double t) => A + (B-A)*t;
    }
    internal readonly record struct Pin(int Vertex, Segment Segment, double T);
    private readonly ConformingMesh mesh;
    private readonly int[] knotCounts;
    private readonly Pin[] pins;
    private readonly BendingSystem system;
    private readonly ISparseMatrix? matrix;
    private readonly IFactor? factor;
    private readonly object gate = new();
    public int VertexCount => mesh.Count;

    public PreparedPolylineWarp(int width, int height, int step, Point[][] moving,
        Point[][] protection, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        knotCounts = moving.Select(line => line.Length).ToArray();
        (mesh,pins,system) = Prepare(width,height,step,moving,protection,token);
        if (system.Size > 0)
        {
            matrix = new CSparseAdapter(system);
            token.ThrowIfCancellationRequested();
            factor = matrix.Factor(ata:false);
            token.ThrowIfCancellationRequested();
        }
    }

    internal static (ConformingMesh Mesh, Pin[] Pins, BendingSystem Energy) Prepare(
        int width, int height, int step, Point[][] moving, Point[][] protection, CancellationToken token,
        Refinement? refinement = null, ShapePrior? prior = null)
    {
        if (moving.Length > 0 && prior != null) throw new ArgumentException("Expected stationary pins.");
        var grid = new Grid(width,height,step,partialEdges:true);
        var sources = moving.Concat(protection).ToArray();
        var segments = new List<Segment>();
        for (int c = 0; c < sources.Length; c++)
        {
            var line = sources[c];
            if (line.Length < 2) throw new ArgumentException("A polyline requires two or more knots.");
            foreach (var p in line) grid.Locate(p);
            for (int i = 0; i+1 < line.Length; i++)
            {
                if ((line[i+1]-line[i]).Length <= Tolerance)
                    throw new ArgumentException("Coincident consecutive knots.");
                segments.Add(new(c,i,line[i],line[i+1]));
            }
        }
        var anchors = new HashSet<Point>(sources.SelectMany(line => line));
        // Include interior crossings so incident curves share one vertex.
        // Collinear overlaps are partitioned by the endpoints already present.
        for (int i = 0; i < segments.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var a = segments[i];
            var u = a.B-a.A;
            for (int j = 0; j < i; j++)
            {
                var b = segments[j];
                var v = b.B-b.A;
                double det = Point.Cross(u,v);
                if (det == 0) continue;
                double t = Point.Cross(b.A-a.A,v)/det;
                double s = Point.Cross(b.A-a.A,u)/det;
                if (t > 0 && t < 1 && s > 0 && s < 1)
                {
                    var p = a.At(t);
                    if (!anchors.Any(q => (p-q).Length <= Tolerance)) anchors.Add(p);
                }
            }
        }
        var knots = anchors.ToHashSet();
        foreach (var segment in segments)
        {
            token.ThrowIfCancellationRequested();
            var cuts = OnSegment(segment,anchors).OrderBy(t => t).ToArray();
            for (int i = 1; i < cuts.Length; i++)
            {
                double start = cuts[i-1], span = cuts[i]-start;
                int parts = (int)Math.Ceiling(span*(segment.B-segment.A).Length/(1.1*step));
                for (int k = 1; k < parts; k++)
                {
                    var p = segment.At(start+span*k/parts);
                    if (!knots.Any(q => (p-q).Length <= Tolerance)) knots.Add(p);
                }
            }
        }
        ConformingMesh mesh;
        Pin[] pins;
        for (int pass = 0; ; pass++)
        {
            mesh = new(width,height,refinement == null ? step : step/2,knots,token,
                refinement == null ? null : refinement.Keep);
            var requests = TraceEdges(mesh,segments,knots,pass,token);
            if (requests == null) continue;
            pins = requests.OrderByDescending(p => p.Segment.Curve >= moving.Length).ToArray();
            break;
        }
        var pinned = Enumerable.Range(0,mesh.Count).Select(mesh.Boundary).ToArray();
        foreach (var pin in pins) pinned[pin.Vertex] = true;
        return (mesh,pins,new BendingSystem(mesh,pinned,step,token,prior));
    }

    // A nearby knot can prevent a chord from being a Delaunay edge.
    // Bisect only missing subedges and recheck the entire triangulation.
    private static List<Pin>? TraceEdges(ConformingMesh mesh, List<Segment> segments,
        HashSet<Point> knots, int pass, CancellationToken token)
    {
        bool refine = false;
        var edges = new HashSet<(int,int)>();
        foreach (var f in mesh.Faces())
        {
            edges.Add((f.A,f.B));
            edges.Add((f.B,f.C));
            edges.Add((f.C,f.A));
        }
        var requests = new List<Pin>();
        foreach (var segment in segments)
        {
            token.ThrowIfCancellationRequested();
            var chain = new List<Pin>();
            for (int i = 0; i < mesh.Count; i++)
                if (Parameter(segment,mesh.Vertex(i)) is double t) chain.Add(new(i,segment,t));
            chain.Sort((a,b) => a.T.CompareTo(b.T));
            if (chain.Count < 2 || chain[0].T != 0 || chain[^1].T != 1)
                throw new ArithmeticException("Missing trace endpoint.");
            for (int j = 1; j < chain.Count; j++)
            {
                int a = chain[j-1].Vertex, b = chain[j].Vertex;
                if (!edges.Contains((a,b)) && !edges.Contains((b,a)))
                {
                    var p = segment.At((chain[j-1].T+chain[j].T)/2);
                    if (pass >= 6)
                        throw new ArgumentException($"Cannot embed curve {segment.Curve}, segment {segment.Start}.");
                    if (!knots.Any(q => (p-q).Length <= Tolerance)) knots.Add(p);
                    refine = true;
                }
            }
            requests.AddRange(chain);
        }
        return refine ? null : requests;
    }

    private static IEnumerable<double> OnSegment(Segment segment, IEnumerable<Point> points)
    {
        foreach (var p in points)
            if (Parameter(segment,p) is double t) yield return t;
    }

    private static double? Parameter(Segment s, Point p)
    {
        if (p == s.A) return 0;
        if (p == s.B) return 1;
        Point d = s.B-s.A;
        double t = Math.Abs(d.X) >= Math.Abs(d.Y) ? (p.X-s.A.X)/d.X : (p.Y-s.A.Y)/d.Y;
        return t > 0 && t < 1 && (s.At(t)-p).Length <= Tolerance ? t : null;
    }

    public Mapping Solve(Point[][] targets, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (targets.Length != knotCounts.Length) throw new ArgumentException("Curve count changed.");
        for (int i = 0; i < knotCounts.Length; i++)
            if (targets[i].Length != knotCounts[i]) throw new ArgumentException("Knot count changed.");
        var d = new Point[mesh.Count];
        var assigned = new bool[mesh.Count];
        foreach (var (v,s,t) in pins)
        {
            Point delta = default;
            if (s.Curve < knotCounts.Length)
            {
                var line = targets[s.Curve];
                delta = (line[s.Start]-s.A)*(1-t)+(line[s.Start+1]-s.B)*t;
                if (!double.IsFinite(delta.Length)) throw new ArgumentException("Invalid target.");
            }
            if ((assigned[v] || mesh.Boundary(v)) && (d[v]-delta).Length > Tolerance)
                throw new ArgumentException($"Conflicting target on curve {s.Curve}, segment {s.Start} at {mesh.Vertex(v)}.");
            if (!assigned[v] && !mesh.Boundary(v)) d[v] = delta;
            assigned[v] = true;
        }
        if (factor != null && matrix != null)
        {
            double[] x = new double[system.Size], y = new double[system.Size];
            double[] dx = new double[system.Size], dy = new double[system.Size];
            system.RightHandSides(d,x,y);
            lock (gate)
            {
                token.ThrowIfCancellationRequested();
                factor.Solve(x,dx);
                token.ThrowIfCancellationRequested();
                factor.Solve(y,dy);
            }
            token.ThrowIfCancellationRequested();
            matrix.Check(x,dx,out _);
            matrix.Check(y,dy,out _);
            for (int i = 0; i < d.Length; i++)
            {
                int k = system.Index(i);
                if (k >= 0) d[i] = new(dx[k],dy[k]);
            }
        }
        var map = new Mapping(mesh,i => d[i]);
        // The difference is affine on every verified subedge. Its maximum
        // norm occurs at one of the endpoints, including shared intersections.
        foreach (var (_,s,t) in pins)
        {
            Point p = s.At(t), expected = p;
            if (s.Curve < knotCounts.Length)
            {
                var line = targets[s.Curve];
                expected = line[s.Start]*(1-t)+line[s.Start+1]*t;
            }
            if (!((map.Forward(p)-expected).Length <= 1e-7))
                throw new ArithmeticException($"Continuous constraint failed on curve {s.Curve}.");
        }
        token.ThrowIfCancellationRequested();
        return map;
    }
}
