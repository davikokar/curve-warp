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

    private readonly record struct Request(Cubic[] Path, bool Offset,double[]? Knots=null,bool Rest=false)
    {
        public Point At(int part,double t)
        {
            if (Knots==null) return Path[part].At(t);
            double u=part+t;
            int i=Array.BinarySearch(Knots,u);
            if (i>=0) return i==Path.Length ? Path[^1].D : Path[i].A;
            i=~i-1;
            return Path[i].At((u-Knots[i])/(Knots[i+1]-Knots[i]));
        }
    }
    private PreparedPolylineWarp.Pin[] initialPins=[];
    public bool InitialOnly => curves.All(c=>c.Guard>=0);
    private readonly record struct Sample(int Segment, double T, Point Source, Point Initial);
    private sealed class Binding(Cubic[] path, Mapping? frame, bool preview, bool protection)
    {
        public readonly Cubic[] Path = path;
        public readonly Mapping? Frame = frame;
        public readonly bool Preview = preview;
        public readonly bool Protection = protection;
        public Binding? BeforeProtection;
        public int Guard=-1;
        public double? Radius;
        public double ChordError;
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
            var guard=new Binding(path.ToArray(),null,false,true){Guard=lines.Count};
            curves.Add(guard);
            var knots = new List<Point>{path[0].A};
            foreach (var part in path) FlattenGuard(part,knots,guard,0);
            lines.Add(knots.ToArray());
        }
        guards = lines.ToArray();
    }

    private void FlattenGuard(Cubic c,List<Point> knots,Binding guard,int depth)
    {
        if (depth > 18 || knots.Count > 4096) throw new ArgumentException("Protection refinement limit.");
        if ((c.D-c.A).Length <= step*1.05 && c.ChordError <= protectionTolerance*.2)
        {
            guard.ChordError = Math.Max(guard.ChordError,c.ChordError);
            knots.Add(c.D);
            return;
        }
        var (a,b) = c.Split();
        FlattenGuard(a,knots,guard,depth+1);
        FlattenGuard(b,knots,guard,depth+1);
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
        RememberConfiguration();
        return curves.Count-1;
    }

    private void RememberConfiguration(bool retainFactor=false)
    {
        foreach (var binding in curves) binding.AtBind = binding.Target;
        atBind = Current;
        bindError = ErrorBound;
        bindProtection = ProtectionBound;
        if (!retainFactor) prepared = null;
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
        if (c.Target.Rest) return SourceAt(id,segment,t);
        var q = c.Target.At(segment,t);
        return c.Target.Offset ? c.Initial(c.Path[segment].At(t))+q : q;
    }

    public Mapping SetTarget(int id,Cubic[] target,CancellationToken token = default) =>
        Edit(id,target,false,tolerance,token);

    // Preview only. The limit applies between hard samples, in original pixels.
    // No changes to mesh, factor, requested positions or protection.
    public Mapping SetPreviewTarget(int id,Cubic[] target,double limit,CancellationToken token = default,
        double[]? knots=null)
    {
        if (!double.IsFinite(limit) || limit<tolerance) throw new ArgumentOutOfRangeException(nameof(limit));
        return Edit(id,target,false,limit,token,knots);
    }

    public Mapping SetOffset(int id,Cubic[] offset,CancellationToken token = default) =>
        Edit(id,offset,true,tolerance,token);

    private static bool Same(Request a, Request b) =>
        a.Offset == b.Offset && a.Rest==b.Rest && a.Knots.AsSpan().SequenceEqual(b.Knots) &&
        a.Path.AsSpan().SequenceEqual(b.Path);

    private void EnsureDomain(CancellationToken token)
    {
        if (mesh!=null) return;
        var domain=PreparedPolylineWarp.Prepare(width,height,step,[],guards,token,refinement,prior);
        mesh=domain.Mesh;
        initialPins=domain.Pins;
        energy=domain.Energy;
        if (correctedMetric) metric=new(mesh,energy,step);
    }

    private Mapping Edit(int id,Cubic[] path,bool offset,double limit,CancellationToken token,double[]? knots=null)
    {
        token.ThrowIfCancellationRequested();
        var edited = curves[id];
        if (edited.Protection || (knots==null && path.Length != edited.Path.Length))
            throw new ArgumentException("Protected path or changed segment count.");
        if (knots!=null && (knots.Length!=path.Length+1 || knots[0]!=0 || knots[^1]!=edited.Path.Length ||
            knots.Zip(knots.Skip(1)).Any(k=>!(k.Second-k.First>1e-10))))
            throw new ArgumentException("Invalid curve correspondence.");
        Validate(path,false);
        var request = new Request(path.ToArray(),offset,knots?.ToArray());
        if (Same(request,edited.Target) && ErrorBound<=limit) return Current;
        return Solve(edited,request,limit,token);
    }

    public BezierSession WithRadius(int id,double? radius,double limit,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (curves[id].Protection || prior!=null || correctedMetric)
            throw new ArgumentException("Influence requires an editable curve and the standard solver.");
        if (radius is double r && (!double.IsFinite(r) || r<=0))
            throw new ArgumentException("Enter a positive radius in original pixels.");
        var next=Fork(false);
        next.curves[id].Radius=radius;
        next.Solve(null,default,limit,token);
        next.RememberConfiguration(retainFactor:true);
        return next;
    }

    // Only the frozen source layout determines the factor. No target or map changes here.
    public void PrepareEdit(CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        if (prepared!=null) return;
        EnsureDomain(token);
        prepared=PrepareConstraints(token);
        Preparations++;
    }

    private ConstrainedBending PrepareConstraints(CancellationToken token)
    {
        var points=curves.SelectMany(c=>c.Samples.Select(s=>s.Source)).ToArray();
        var bands=new List<InfluencePlan.Band>();
        bool localOnly=true;
        int start=0;
        foreach (var curve in curves)
        {
            if (curve.Radius is double radius) bands.Add(new(start,curve.Samples.Count,radius));
            else if (!curve.Protection) localOnly=false;
            start+=curve.Samples.Count;
        }
        if (bands.Count==0) return new(mesh!,energy!,points,token);
        var plan=new InfluencePlan(mesh!,energy!,points,bands,localOnly,token);
        var active=localOnly ? new BendingSystem(mesh!,plan.Pinned,step,token) : energy!;
        return new(mesh!,active,points,token,plan);
    }

    public Mapping ResetTarget(int id,double limit,CancellationToken token)
    {
        var curve=curves[id];
        if (curve.Protection) throw new ArgumentException("Protected curve.");
        return Solve(curve,new(curve.Path,false,Rest:true),limit,token);
    }

    // Structural commands operate on private forks. Keep the mesh even
    // when an early guard is released: later captures refer to its faces.
    public BezierSession Without(int id,double limit,CancellationToken token)
    {
        var next=Fork(false);
        int guard=curves[id].Guard;
        next.curves.RemoveAt(id);
        if (guard>=0) next.RebuildPins(token);
        next.Solve(null,default,limit,token);
        next.RememberConfiguration();
        return next;
    }

    private void RebuildPins(CancellationToken token)
    {
        EnsureDomain(token);
        var active=curves.Select(c=>c.Guard).ToHashSet();
        var pinned=Enumerable.Range(0,mesh!.Count).Select(mesh.Boundary).ToArray();
        foreach (var pin in initialPins)
            if (active.Contains(pin.Segment.Curve)) pinned[pin.Vertex]=true;
        energy=new(mesh,pinned,step,token,prior);
        if (correctedMetric) metric=new(mesh,energy,step);
    }

    public BezierSession AsProtection(int id,Cubic[] path,CancellationToken token)
    {
        var next=Fork(false);
        if (curves[id].Protection) throw new ArgumentException("Already protected.");
        next.ProtectPreview(path,token);
        next.curves[id]=next.curves[^1];
        next.curves[id].BeforeProtection=curves[id].Copy();
        next.curves.RemoveAt(next.curves.Count-1);
        return next;
    }

    public (BezierSession Session,bool Restored) AsBinding(int id,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var locked=curves[id];
        if (!locked.Protection) throw new ArgumentException("Already bound.");
        var next=Fork(false);
        // A direct round trip can reuse the exact original sampling and target.
        // After another deformation, capture the visible trace against the current map.
        bool restore=locked.BeforeProtection!=null &&
            (locked.Frame==Current || Current.Identity && locked.Frame?.Identity==true);
        if (restore) next.curves[id]=locked.BeforeProtection!.Copy();
        else
        {
            next.Bind(locked.Path,token:token);
            next.curves[id]=next.curves[^1];
            next.curves.RemoveAt(next.curves.Count-1);
            next.curves[id].Radius=locked.BeforeProtection?.Radius;
            if (locked.Guard>=0) next.RebuildPins(token);
        }
        next.RememberConfiguration();
        return (next,restore);
    }

    private Mapping Solve(Binding? edited,Request request,double limit,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!double.IsFinite(limit) || limit<tolerance) throw new ArgumentOutOfRangeException(nameof(limit));
        Request Requested(Binding c) => c == edited ? request : c.Target;
        Mapping accepted = atBind;
        double error = bindError, protection = bindProtection;
        int iterations = 0;
        if (edited==null || !curves.All(c => Same(Requested(c),c.AtBind)))
        {
            PrepareEdit(token);
            var targets = new List<Point>();
            foreach (var curve in curves)
            {
                var r = Requested(curve);
                foreach (var s in curve.Samples)
                {
                    if (curve.Protection) { targets.Add(s.Initial); continue; }
                    if (r.Rest) { targets.Add(s.Source); continue; }
                    var p = r.At(s.Segment,s.T);
                    targets.Add(r.Offset ? s.Initial+p : p);
                }
            }
            try { accepted = prepared!.Solve(targets.ToArray(),token,metric,out iterations); }
            catch (ConstraintConflictException conflict)
            {
                var p=conflict.Location;
                conflict.FixedEdge=p.X==0 || p.X==width || p.Y==0 || p.Y==height;
                conflict.CurveNumbers=Enumerable.Range(0,curves.Count)
                    .Where(i=>curves[i].Samples.Any(s=>s.Source==p)).Select(i=>i+1).ToArray();
                throw;
            }
            (error,protection)=CheckCurves(accepted,Requested,limit,token);
        }
        if (error>limit) throw new CurveAccuracyException("The saved binding exceeds the requested precision.");
        token.ThrowIfCancellationRequested();
        if (edited!=null) edited.Target = request;
        Iterations = iterations;
        ErrorBound = error;
        ProtectionBound = protection;
        return Current = accepted;
    }

    // Recheck frozen correspondence without preparing a factor or changing the accepted mesh.
    public void ValidateFinal(CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        if (!double.IsFinite(ErrorBound) || ErrorBound<0 || !(ProtectionBound<=protectionTolerance))
            throw new CurveAccuracyException("Invalid accepted deformation bounds.");
        foreach (var curve in curves)
        foreach (var sample in curve.Samples)
        {
            token.ThrowIfCancellationRequested();
            var request=curve.Target;
            var target=curve.Protection ? sample.Initial : request.Rest ? sample.Source :
                request.At(sample.Segment,sample.T)+(request.Offset ? sample.Initial : default);
            if (!((Current.Forward(sample.Source)-target).Length<=1e-7))
                throw new ArithmeticException("Final constraint check failed.");
        }
        // Approximate changes only the between-sample fit. Never widen the accepted bound.
        CheckCurves(Current,c=>c.Target,Math.Max(tolerance,ErrorBound),token);
    }

    private (double Error,double Protection) CheckCurves(Mapping accepted,Func<Binding,Request> Requested,
        double limit,CancellationToken token)
    {
        double protection=0;
        foreach (var guard in curves)
            if (guard.Guard>=0)
                protection=Math.Max(protection,guard.ChordError*accepted.DisplacementSlope+1e-7);
        if (!(protection <= protectionTolerance)) throw new ArithmeticException("Protection budget exceeded.");
        double error = 0;
        foreach (var curve in curves)
        {
            if (curve.Protection && curve.Frame==null) continue;
            var r = Requested(curve);
            foreach (var (c,target) in Sections(curve,r))
            {
                var diff = r.Rest ? default : r.Offset ? default(Cubic)-target : c-target;
                var reference = curve.Preview || r.Offset ? curve.Frame : null;
                if (r.Rest) reference=null;
                double l = accepted.DisplacementSlope+(reference?.DisplacementSlope ?? 0);
                if (curve.Preview && curve.Frame is { } capture)
                    l *= (1+capture.DisplacementSlope)/capture.MinimumAreaRatio;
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
        return (error,protection);
    }

    // Walk the common partition. Neither anchor insertion nor removal
    // resamples the original binding or changes the factor's hard rows.
    private static IEnumerable<(Cubic,Cubic)> Sections(Binding curve,Request r)
    {
        if (r.Knots==null)
        {
            for (int i=0;i<curve.Path.Length;i++) yield return (curve.Path[i],r.Path[i]);
            yield break;
        }
        int a=0,b=0;
        double start=0;
        while (a<curve.Path.Length)
        {
            double end=Math.Min(a+1,r.Knots[b+1]);
            Cubic Slice(Cubic c,double lo,double hi)
            {
                if (end<hi) c=c.Split((end-lo)/(hi-lo)).Left;
                return start==lo ? c : c.Split((start-lo)/(end-lo)).Right;
            }
            yield return (Slice(curve.Path[a],a,a+1),Slice(r.Path[b],r.Knots[b],r.Knots[b+1]));
            if (end==a+1) a++;
            if (end==r.Knots[b+1]) b++;
            start=end;
        }
    }

    private double Bound(Mapping map,Binding curve,Mapping? reference,Cubic input,Cubic diff,
        double slope,int depth,double limit,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var mid = input.At(.5);
        var p = curve.Source(mid);
        // Reset on a deformed preview follows F_bind^-1(input), which is
        // generally not cubic. Bound displacement directly in that case.
        var hull = curve.Preview && curve.Frame!=null && reference==null
            ? double.PositiveInfinity : map.HullBound(reference,curve.Preview,p,input,diff);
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
