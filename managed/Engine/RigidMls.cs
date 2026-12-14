using CurveWarp.Geometry;

namespace CurveWarp.Deformation;

// Diagnostic only. Sampling an interpolating rigid fit on a grid can violate
// hard constraints between vertices. Never publish this as an accepted edit.
internal sealed class RigidMls
{
    private readonly Grid grid;
    private readonly Point[] samples;
    private readonly Point[] controls;
    private readonly int[] slots;
    private readonly int[] movable;
    private readonly LocalFit[] fits;
    private readonly int alpha;

    public RigidMls(int width, int height, int step, Point[] sources, int borderStep, int alpha = 1)
    {
        grid = new Grid(width, height, step);
        if (alpha is not (1 or 2) || borderStep <= 0 || width % borderStep != 0 || height % borderStep != 0)
            throw new ArgumentException("Invalid MLS exponent or border spacing.");
        this.alpha = alpha;
        samples = sources.ToArray();
        var anchors = new HashSet<Point>();
        for (int x = 0; x <= width; x += borderStep)
        {
            anchors.Add(new(x, 0));
            anchors.Add(new(x, height));
        }
        for (int y = 0; y <= height; y += borderStep)
        {
            anchors.Add(new(0, y));
            anchors.Add(new(width, y));
        }
        foreach (var p in samples)
        {
            grid.Locate(p);
            anchors.Add(p);
        }
        controls = anchors.OrderBy(p => p.X).ThenBy(p => p.Y).ToArray();
        var index = controls.Select((p,i) => (p,i)).ToDictionary(t => t.p, t => t.i);
        slots = samples.Select(p => index[p]).ToArray();
        movable = slots.Distinct().Where(i => controls[i].X > 0 && controls[i].X < width &&
            controls[i].Y > 0 && controls[i].Y < height).Order().ToArray();
        fits = new LocalFit[(grid.Columns-2)*(grid.Rows-2)];
        for (int i = 0; i < grid.Count; i++)
        {
            int k = grid.FreeIndex(i);
            if (k >= 0) fits[k] = Prepare(grid.Vertex(i), controls, alpha);
        }
    }

    private static double Weight(Point d, int alpha)
    {
        double w = 1 / (d.X*d.X + d.Y*d.Y);
        return alpha == 1 ? w : w*w;
    }

    // Cache O(vertices) source moments. Distances are relative to the query.
    private readonly record struct LocalFit(Point Query, int Pin, Point Center, double Mass, double Inertia);

    private static LocalFit Prepare(Point p, Point[] points, int alpha)
    {
        Point sum = default;
        double mass = 0;
        for (int i = 0; i < points.Length; i++)
        {
            if (p == points[i]) return new(p, i, default, 0, 0);
            var r = points[i] - p;
            double w = Weight(r, alpha);
            mass += w;
            sum += r*w;
        }
        Point center = sum*(1/mass);
        double inertia = 0;
        foreach (var point in points)
        {
            Point r = point-p, d = r-center;
            inertia += Weight(r, alpha)*(d.X*d.X+d.Y*d.Y);
        }
        if (!double.IsFinite(inertia) || inertia <= 0) throw new ArithmeticException("Degenerate MLS sources.");
        return new(p, -1, center, mass, inertia);
    }

    private static Point Displacement(LocalFit fit, Point[] points, Point[] offsets, int alpha,
        int[] movable)
    {
        if (fit.Pin >= 0) return offsets[fit.Pin];
        // Centered source vectors sum to zero with these weights, so target
        // translation cancels from the dot and cross moments of the rotation.
        double dot = fit.Inertia, cross = 0;
        Point sum = default;
        foreach (int i in movable)
        {
            Point r = points[i] - fit.Query, d = r - fit.Center;
            Point t = offsets[i]*Weight(r, alpha);
            sum += t;
            dot += d.X*t.X + d.Y*t.Y;
            cross += Point.Cross(d, t);
        }
        double norm = double.Hypot(dot, cross);
        if (!double.IsFinite(norm) || norm <= 1e-12*fit.Inertia)
            throw new ArithmeticException("Undefined MLS rotation.");
        double c = dot/norm, s = cross/norm;
        Point a = fit.Center;
        return sum*(1/fit.Mass) + new Point((1-c)*a.X+s*a.Y, (1-c)*a.Y-s*a.X);
    }

    internal static Point Evaluate(Point p, Point[] points, Point[] offsets, int alpha) =>
        p + Displacement(Prepare(p, points, alpha), points, offsets, alpha,
            Enumerable.Range(0,points.Length).ToArray());

    public Mapping Trial(Point[] targets, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (targets.Length != samples.Length) throw new ArgumentException("Target count changed.");
        var offsets = new Point[controls.Length];
        var seen = new bool[controls.Length];
        for (int j = 0; j < samples.Length; j++)
        {
            int i = slots[j];
            Point p = samples[j], d = targets[j]-p;
            if (!double.IsFinite(d.Length)) throw new ArgumentException("Invalid MLS target.");
            if (d != default && (p.X == 0 || p.X == grid.Width || p.Y == 0 || p.Y == grid.Height))
                throw new ArgumentException("Fixed border conflict.");
            if (seen[i] && offsets[i] != d) throw new ArgumentException("Coincident targets disagree.");
            seen[i] = true;
            offsets[i] = d;
        }
        var dx = new double[fits.Length];
        var dy = new double[fits.Length];
        for (int k = 0; k < fits.Length; k++)
        {
            if (k % (grid.Columns-2) == 0) token.ThrowIfCancellationRequested();
            (dx[k], dy[k]) = Displacement(fits[k], controls, offsets, alpha, movable);
        }
        return new Mapping(grid, dx, dy);
    }
}
