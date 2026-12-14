namespace CurveWarp.Geometry;

// Rectangular domain. Only accept a triangulation after checking that every
// requested polyline is an actual chain of edges (see PreparedPolylineWarp).
internal sealed class ConformingMesh : IMesh
{
    private readonly Point[] points;
    private readonly Face[] faces;
    private readonly List<Face>[] bins;
    private readonly int step, columns, rows;
    public int Width { get; }
    public int Height { get; }
    public int Count => points.Length;
    public Point Vertex(int i) => points[i];
    public Triangle Source(Face f) => new(points[f.A],points[f.B],points[f.C]);
    public IEnumerable<Face> Faces() => faces;
    public bool Boundary(int i) => points[i].X == 0 || points[i].Y == 0 ||
        points[i].X == Width || points[i].Y == Height;

    private int Column(double x) => Math.Min((int)x / step, columns-1);
    private int Row(double y) => Math.Min((int)y / step, rows-1);

    public Face Locate(Point p)
    {
        if (!(p.X >= 0 && p.X <= Width && p.Y >= 0 && p.Y <= Height))
            throw new ArgumentOutOfRangeException(nameof(p));
        foreach (var f in bins[Row(p.Y)*columns+Column(p.X)])
        {
            var (u,v) = Source(f).Coordinates(p);
            if (u >= -1e-11 && v >= -1e-11 && u+v <= 1+1e-11) return f;
        }
        throw new ArithmeticException("No source triangle at query.");
    }

    public ConformingMesh(int width, int height, int spacing, IEnumerable<Point> knots,
        CancellationToken token, Func<Point,bool>? keep = null)
    {
        var grid = new Grid(width,height,spacing,partialEdges:true);
        (Width,Height,step,columns,rows) = (width,height,spacing,grid.Columns-1,grid.Rows-1);
        Point[] corners = [new(0,0),new(width,0),new(width,height),new(0,height)];
        var anchors = knots.Distinct().OrderBy(p => p.X).ThenBy(p => p.Y).ToArray();
        var vertices = new HashSet<Point>(corners);
        var omit = new bool[grid.Count];
        foreach (var p in anchors)
        {
            grid.Locate(p);
            vertices.Add(p);
            int left = Column(p.X), top = Row(p.Y);
            for (int y = top; y <= top+1; y++)
            for (int x = left; x <= left+1; x++)
            {
                int i = grid.Columns*y+x;
                if ((p-grid.Vertex(i)).Length < .55*step) omit[i] = true;
            }
        }
        // Keep background vertices clear of the prescribed edges. Short,
        // well-separated chords then tend to be Delaunay edges.
        for (int i = 0; i < grid.Count; i++)
        {
            if (i % grid.Columns == 0) token.ThrowIfCancellationRequested();
            if (!omit[i] && (keep == null || keep(grid.Vertex(i)))) vertices.Add(grid.Vertex(i));
        }
        points = [..corners, ..vertices.Except(corners).OrderBy(p => p.X).ThenBy(p => p.Y)];
        faces = Triangulate(token);
        bins = Enumerable.Range(0, checked(rows*columns)).Select(_ => new List<Face>()).ToArray();
        var edges = new Dictionary<(int,int),int>();
        var used = new bool[Count];
        double area = 0;
        foreach (var f in faces)
        {
            var t = Source(f);
            area += t.Area2;
            used[f.A] = used[f.B] = used[f.C] = true;
            AddEdge(f.A,f.B);
            AddEdge(f.B,f.C);
            AddEdge(f.C,f.A);
            int left = Column(Math.Min(t.A.X,Math.Min(t.B.X,t.C.X)));
            int right = Column(Math.Max(t.A.X,Math.Max(t.B.X,t.C.X)));
            int top = Row(Math.Min(t.A.Y,Math.Min(t.B.Y,t.C.Y)));
            int bottom = Row(Math.Max(t.A.Y,Math.Max(t.B.Y,t.C.Y)));
            for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++) bins[y*columns+x].Add(f);
        }
        if (used.Contains(false) || Math.Abs(area/(2.0*width*height)-1) > 1e-10)
            throw new ArithmeticException("Incomplete source mesh.");
        foreach (var ((i,j),count) in edges)
            if (count != 2 && !(count == 1 &&
                ((points[i].X == points[j].X && (points[i].X == 0 || points[i].X == Width)) ||
                 (points[i].Y == points[j].Y && (points[i].Y == 0 || points[i].Y == Height)))))
                throw new ArithmeticException("Invalid interior edge.");

        void AddEdge(int i, int j)
        {
            var edge = (Math.Min(i,j),Math.Max(i,j));
            edges[edge] = edges.GetValueOrDefault(edge)+1;
        }
    }

    private readonly record struct Circle(Face Face, Point Center, double Radius);

    // Incremental Bowyer-Watson inside a fixed rectangle. Retire circles
    // strictly left of the sweep. Keep the old diagonal on cocircular ties.
    private Face[] Triangulate(CancellationToken token)
    {
        var active = new List<Circle>();
        var done = new List<Face>();
        var rim = new HashSet<(int,int)>();
        void Toggle(int a, int b)
        {
            if (!rim.Remove((b,a)) && !rim.Add((a,b)))
                throw new ArithmeticException("Nonmanifold insertion cavity.");
        }
        void Insert(int a, int b, int c)
        {
            Point u = points[b]-points[a], v = points[c]-points[a];
            double cross = Point.Cross(u,v);
            if (cross == 0 && Boundary(a) && Boundary(b) && Boundary(c)) return;
            if (!(cross > 1e-9*step*step))
                throw new ArithmeticException("Degenerate source face. Refine or separate the traces.");
            double uu = u.X*u.X+u.Y*u.Y, vv = v.X*v.X+v.Y*v.Y;
            Point offset = new Point(uu*v.Y-vv*u.Y,vv*u.X-uu*v.X)*(.5/cross);
            active.Add(new(new(a,b,c),points[a]+offset,offset.Length));
        }
        Insert(0,1,2);
        Insert(0,2,3);
        for (int i = 4; i < Count; i++)
        {
            if ((i & 63) == 0) token.ThrowIfCancellationRequested();
            rim.Clear();
            var p = points[i];
            for (int j = active.Count-1; j >= 0; j--)
            {
                var circle = active[j];
                var f = circle.Face;
                if (circle.Center.X+circle.Radius < p.X-1e-9) done.Add(f);
                else if ((p-circle.Center).Length < circle.Radius-1e-11)
                {
                    Toggle(f.A,f.B);
                    Toggle(f.B,f.C);
                    Toggle(f.C,f.A);
                }
                else continue;
                active[j] = active[^1];
                active.RemoveAt(active.Count-1);
            }
            if (rim.Count == 0) throw new ArithmeticException("Unresolved source insertion.");
            foreach (var (a,b) in rim) Insert(a,b,i);
        }
        done.AddRange(active.Select(c => c.Face));
        return done.ToArray();
    }
}
