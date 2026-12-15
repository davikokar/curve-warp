using CurveWarp.Geometry;

namespace CurveWarp.Deformation;

public sealed class CurveAccuracyException(string message) : ArithmeticException(message);

// One fixed original-coordinate domain per session. Binding only captures
// correspondence. Every accepted edit solves the complete absolute configuration.
public sealed class BezierSession
{
    private readonly int width, height, step;
    private readonly double tolerance, protectionTolerance;
    private List<Binding> curves = new();
    private readonly Point[][] guards;
    private double guardError;
    private ConformingMesh? mesh;
    private BendingSystem? energy;
    private readonly bool correctedMetric;
    private readonly ShapePrior? prior;
    private readonly Refinement? refinement;
    private MetricBending? metric;
    public int Iterations { get; private set; }
    public int VertexCount => mesh?.Count ?? 0;
    private ConstrainedBending? prepared;
    private Mapping atBind;
    private double bindError, bindProtection;
    public Mapping Current { get; private set; }
    public int Preparations { get; private set; }
    public double ErrorBound { get; private set; }
    public double ProtectionBound { get; private set; }
    public int KnotCount => guards.Sum(line => line.Length)+curves.Sum(c => c.Samples.Count);

    private readonly record struct Request(Cubic[] Path, bool Offset);
    private readonly record struct Sample(int Segment, double T, Point Source, Point Initial);
    private sealed class Binding(Cubic[] path, Mapping? frame, bool preview, bool protection)
    {
        public readonly Cubic[] Path = path;
        public readonly Mapping? Frame = frame;
        public readonly bool Preview = preview;
        public readonly bool Protection = protection;
        public readonly List<Sample> Samples = new();
        public Request Target = new(new Cubic[path.Length],true);
        public Request AtBind;
        public Binding Copy() => (Binding)MemberwiseClone();
        public Point Source(Point p) => Preview && Frame != null ? Frame.Inverse(p) : p;
        public Point Initial(Point p) => !Preview && Frame != null ? Frame.Forward(p) : p;
    }

    // Single writer only. Frozen samples, maps and numerical caches are shared.
    // Request fields are replaced on edit, never modified in place.
    public BezierSession Fork(bool retainFactor=true)
    {
        var copy = (BezierSession)MemberwiseClone();
        copy.curves = curves.Select(c => c.Copy()).ToList();
        // Retired constraint layouts must not pin their sparse factors in history.
        if (!retainFactor) copy.prepared=null;
        return copy;
    }

    public BezierSession(int width, int height, int step, Cubic[][]? protection = null,
        double tolerance = .05, double protectionTolerance = .002, bool correctedMetric = false,
        Cubic[]? refinementGuides = null, ShapePrior? prior = null)
    {
        if (!(tolerance >= 1e-6 && tolerance <= .5 && protectionTolerance >= 1e-6 &&
              protectionTolerance <= tolerance)) throw new ArgumentOutOfRangeException(nameof(tolerance));
        (this.width,this.height) = (width,height);
        this.correctedMetric = correctedMetric;
        if (prior != null && (correctedMetric || prior.Width != 0 &&
            (width != prior.Width || height != prior.Height)))
            throw new ArgumentException("Shape priors require the matching image and source metric.");
        this.prior = prior;
        (this.tolerance,this.protectionTolerance) = (tolerance,protectionTolerance);
        var grid = new Grid(width,height,step,partialEdges:true);
        // Resolve shorter, high-curvature traces without changing the domain
        // when a subsequent moving feature is added.
        int spacing = step;
        while (spacing > 1 && spacing%2 == 0 &&
            spacing > Math.Min(width,height)/64.0*Math.Sqrt(tolerance/.05)) spacing /= 2;
        this.step = spacing;
        if (refinementGuides is { Length: > 0 })
        {
            foreach (var c in refinementGuides) Validate([c],true);
            refinement = new(spacing,refinementGuides);
        }
        Current = atBind = new Mapping(grid,_ => default);
        var lines = new List<Point[]>();
        foreach (var path in protection ?? [])
        {
            Validate(path,true);
            curves.Add(new(path.ToArray(),null,false,true));
            var knots = new List<Point>{path[0].A};
            foreach (var part in path) FlattenGuard(part,knots,0);
            lines.Add(knots.ToArray());
        }
        guards = lines.ToArray();
    }

    private void FlattenGuard(Cubic c,List<Point> knots,int depth)
    {
        if (depth > 18 || knots.Count > 4096) throw new ArgumentException("Protection refinement limit.");
        if ((c.D-c.A).Length <= step*1.05 && c.ChordError <= protectionTolerance*.2)
        {
            guardError = Math.Max(guardError,c.ChordError);
            knots.Add(c.D);
            return;
        }
        var (a,b) = c.Split();
        FlattenGuard(a,knots,depth+1);
        FlattenGuard(b,knots,depth+1);
    }

    private void Validate(Cubic[] path, bool inside)
    {
        if (path.Length == 0) throw new ArgumentException("Empty path.");
        for (int i = 0; i < path.Length; i++)
        {
            var c = path[i];
            if (i != 0 && path[i-1].D != c.A) throw new ArgumentException("Disconnected cubics.");
            if (inside && c.Radius(c.A) < 1e-9) throw new ArgumentException("Degenerate source cubic.");
            foreach (var p in new[] { c.A,c.B,c.C,c.D })
                if (!double.IsFinite(p.Length) || inside && (p.X < 0 || p.X > width || p.Y < 0 || p.Y > height))
                    throw new ArgumentException("Invalid control point.");
        }
    }

    public int Bind(Cubic[] path, bool onPreview = true, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        Validate(path,true);
        var curve = new Binding(path.ToArray(),Current.Identity ? null : Current,onPreview,false);
        for (int i = 0; i < path.Length; i++)
        {
            var c = path[i];
            foreach (double t in Parameters(curve,i))
            {
                token.ThrowIfCancellationRequested();
                if (t == 0 && i > 0) continue;
                var p = c.At(t);
                var source = curve.Source(p);
                var initial = curve.Initial(p);
                if ((Current.Forward(source)-initial).Length > 1e-7)
                    throw new ArithmeticException("Binding correspondence failed.");
                curve.Samples.Add(new(i,t,source,initial));
            }
        }
        return Capture(curve,token);
    }

    // Keep the accepted map and the original mesh. On each visible triangle
    // the change from the captured map to a future one is affine, so fixing
    // both ends of a clipped chord holds the complete chord in place.
    public int ProtectPreview(Cubic[] path,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        Validate(path,true);
        EnsureDomain(token);
        var frame=Current.Identity ? new Mapping(mesh!,_=>default) : Current;
        var curve=new Binding(path.ToArray(),frame,true,true);
        var points=new Dictionary<Point,Point>();
        for (int i=0;i<path.Length;i++)
        {
            var c=path[i];
            if (c.ChordError>1e-9)
            {
                frame.PinCurvedTrace(c,points,token);
                continue;
            }
            foreach (var p in frame.ChordCuts(c.A,c.D,token))
            {
                var source=frame.Inverse(p);
                if ((frame.Forward(source)-p).Length>1e-7)
                    throw new ArithmeticException("Protection correspondence failed.");
                points[source]=p;
            }
        }
        foreach (var (source,p) in points) curve.Samples.Add(new(0,0,source,p));
        return Capture(curve,token);
    }

    private int Capture(Binding curve,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        curves.Add(curve);
        foreach (var binding in curves) binding.AtBind = binding.Target;
        atBind = Current;
        bindError = ErrorBound;
        bindProtection = ProtectionBound;
        prepared = null;
        return curves.Count-1;
    }

    // Space equations along the original domain, even for a compressed
    // preview. Two preview samples in one source cell can be dependent.
    private IEnumerable<double> Parameters(Binding curve,int segment)
    {
        var c = curve.Path[segment];
        var a = curve.Source(c.A);
        var b = curve.Source(c.D);
        bool horizontal = Math.Abs(b.X-a.X) >= Math.Abs(b.Y-a.Y);
        double Axis(Point p) => horizontal ? p.X : p.Y;
        double direction = Axis(b) > Axis(a) ? 1 : -1;
        double At(double t) => direction*Axis(curve.Source(c.At(t)));
        double first = direction*Axis(a), last = direction*Axis(b);
        yield return 0;
        double previous = first;
        for (int i = 1; i <= 16; i++)
        {
            double current = At(i/16.0);
            if (current <= previous)
            {
                double length = (c.B-c.A).Length+(c.C-c.B).Length+(c.D-c.C).Length;
                int count = Math.Max(2,(int)Math.Ceiling(length/step));
                for (int k = 1; k < count; k++) yield return (double)k/count;
                yield return 1;
                yield break;
            }
            previous = current;
        }
        int pitch = refinement == null ? step : step/2;
        for (double x = (Math.Floor(first/pitch)+1)*pitch; x < last-1e-8; x += pitch)
        {
            if (x <= first+1e-8) continue;
            double lo = 0, hi = 1;
            for (int j = 0; j < 52; j++)
            {
                double t = (lo+hi)*.5;
                double z = At(t);
                if (z == x) { lo = hi = t; break; }
                if (z < x) lo = t;
                else hi = t;
            }
            double parameter = (lo+hi)*.5;
            bool fine = refinement?.Contains(curve.Source(c.At(parameter))) == true;
            if (!fine && x%step != 0) continue;
            // Segment endpoints are already exact equations. Avoid imposing
            // a nearly coincident grid crossing in the same affine face.
            double clearance = .45*(fine ? pitch : step);
            if (segment > 0 && x-first < clearance) continue;
            if (segment+1 < curve.Path.Length && last-x < clearance) continue;
            yield return parameter;
        }
        yield return 1;
    }

    public Point SourceAt(int id, int segment, double t)
    {
        var c = curves[id];
        return c.Source(c.Path[segment].At(t));
    }

    public Point TargetAt(int id, int segment, double t)
    {
        var c = curves[id];
        var q = c.Target.Path[segment].At(t);
        return c.Target.Offset ? c.Initial(c.Path[segment].At(t))+q : q;
    }

    public Mapping SetTarget(int id,Cubic[] target,CancellationToken token = default) =>
        Edit(id,target,false,tolerance,token);

    // Preview only. The limit applies between hard samples, in original pixels.
    // No changes to mesh, factor, requested positions or protection.
    public Mapping SetPreviewTarget(int id,Cubic[] target,double limit,CancellationToken token = default)
    {
        if (!double.IsFinite(limit) || limit<tolerance) throw new ArgumentOutOfRangeException(nameof(limit));
        return Edit(id,target,false,limit,token);
    }

    public Mapping SetOffset(int id,Cubic[] offset,CancellationToken token = default) =>
        Edit(id,offset,true,tolerance,token);

    private static bool Same(Request a, Request b) =>
        a.Offset == b.Offset && a.Path.AsSpan().SequenceEqual(b.Path);

    private void EnsureDomain(CancellationToken token)
    {
        if (mesh!=null) return;
        var domain=PreparedPolylineWarp.Prepare(width,height,step,[],guards,token,refinement,prior);
        mesh=domain.Mesh;
        energy=domain.Energy;
        if (correctedMetric) metric=new(mesh,energy,step);
    }

    private Mapping Edit(int id,Cubic[] path,bool offset,double limit,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var edited = curves[id];
        if (edited.Protection || path.Length != edited.Path.Length)
            throw new ArgumentException("Protected path or changed segment count.");
        Validate(path,false);
        var request = new Request(path.ToArray(),offset);
        if (Same(request,edited.Target) && ErrorBound<=limit) return Current;
        Request Requested(Binding c) => c == edited ? request : c.Target;
        Mapping accepted = atBind;
        double error = bindError, protection = bindProtection;
        int iterations = 0;
        if (!curves.All(c => Same(Requested(c),c.AtBind)))
        {
            EnsureDomain(token);
            if (prepared == null)
            {
                var points = curves.SelectMany(c => c.Samples.Select(s => s.Source)).ToArray();
                prepared = new(mesh!,energy!,points,token);
                Preparations++;
            }
            var targets = new List<Point>();
            foreach (var curve in curves)
            {
                var r = Requested(curve);
                foreach (var s in curve.Samples)
                {
                    if (curve.Protection) { targets.Add(s.Initial); continue; }
                    var p = r.Path[s.Segment].At(s.T);
                    targets.Add(r.Offset ? s.Initial+p : p);
                }
            }
            accepted = prepared.Solve(targets.ToArray(),token,metric,out iterations);
            protection = guards.Length == 0 ? 0 : guardError*accepted.DisplacementSlope+1e-7;
            if (!(protection <= protectionTolerance)) throw new ArithmeticException("Protection budget exceeded.");
            error = 0;
            foreach (var curve in curves)
            {
                if (curve.Protection && curve.Frame==null) continue;
                var r = Requested(curve);
                for (int j = 0; j < curve.Path.Length; j++)
                {
                    var c = curve.Path[j];
                    var diff = r.Offset ? default(Cubic)-r.Path[j] : c-r.Path[j];
                    var reference = curve.Preview || r.Offset ? curve.Frame : null;
                    double l = accepted.DisplacementSlope+(reference?.DisplacementSlope ?? 0);
                    if (curve.Preview && reference != null)
                        l *= (1+reference.DisplacementSlope)/reference.MinimumAreaRatio;
                    if (curve.Protection)
                    {
                        try
                        {
                            protection=Math.Max(protection,Bound(accepted,curve,reference,c,default,l,0,protectionTolerance,token));
                        }
                        catch (CurveAccuracyException e)
                        {
                            throw new ArithmeticException("Protection budget exceeded.",e);
                        }
                        continue;
                    }
                    double bound;
                    try { bound=Bound(accepted,curve,reference,c,diff,l,0,tolerance,token); }
                    catch (CurveAccuracyException) when (limit>tolerance)
                    {
                        bound=Bound(accepted,curve,reference,c,diff,l,0,limit,token);
                    }
                    error=Math.Max(error,bound);
                }
            }
        }
        if (error>limit) throw new CurveAccuracyException("The saved binding exceeds the requested precision.");
        token.ThrowIfCancellationRequested();
        edited.Target = request;
        Iterations = iterations;
        ErrorBound = error;
        ProtectionBound = protection;
        return Current = accepted;
    }

    private double Bound(Mapping map,Binding curve,Mapping? reference,Cubic input,Cubic diff,
        double slope,int depth,double limit,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var mid = input.At(.5);
        var p = curve.Source(mid);
        var hull = map.HullBound(reference,curve.Preview,p,input,diff);
        if (hull <= limit) return hull;
        var d = map.Forward(p)-(reference?.Forward(p) ?? p);
        double upper = diff.Radius(default(Point)-d)+slope*input.Radius(mid);
        if (upper <= limit) return upper;
        // A held preview trace can cross a highly compressed triangle. The
        // inverse stretch bound needs finer intervals at those crossings.
        if (depth >= (curve.Protection ? 32 : 20) || (d+diff.At(.5)).Length > limit)
            throw new CurveAccuracyException($"Unresolved curve near {p}, residual {(d+diff.At(.5)).Length}.");
        var (a,b) = input.Split();
        var (u,v) = diff.Split();
        return Math.Max(Bound(map,curve,reference,a,u,slope,depth+1,limit,token),
            Bound(map,curve,reference,b,v,slope,depth+1,limit,token));
    }
}
