using System.Collections.Immutable;
using CurveWarp.Deformation;
using CurveWarp.Geometry;
using CurveWarp.Imaging;

namespace CurveWarp.Editing;

public sealed class Photo(int width,int height,int rasterWidth,int rasterHeight,ReadOnlySpan<byte> pixels,
    ImmutableArray<byte> encodedOriginal=default,bool rgb16=false,bool alpha=false)
{
    public bool HasAlpha { get; }=alpha;
    public int Channels => HasAlpha ? 4 : 3;
    public string Format => (HasAlpha ? "RGBA" : "RGB")+Depth;
    public int Depth { get; }=rgb16 ? 16 : 8;
    public ImmutableArray<byte> EncodedOriginal { get; }=encodedOriginal;
    private readonly byte[] original = pixels.Length==checked(rasterWidth*rasterHeight*(alpha ? 4 : 3))
        ? pixels.ToArray() : throw new ArgumentException("Unexpected preview channel count.");
    public int Width { get; }=width;
    public int Height { get; }=height;
    public int RasterWidth { get; }=rasterWidth;
    public int RasterHeight { get; }=rasterHeight;
    public ReadOnlySpan<byte> Original => original;
    internal byte[] Render(Mapping map,CancellationToken token) =>
        Renderer.RenderPreview(map,original,RasterWidth,RasterHeight,token:token,alpha:HasAlpha);
}

public sealed record Feature(Trace Path,bool Protected,Trace SourcePath,bool Visible=true,double? Radius=null)
{
    public int Id { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unbound { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool WasProtected { get; init; }
    internal int BindingOrder { get; init; }
    public const int MaxNameLength=100;
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; internal init; }
    internal static bool ValidName(string name) => name.Length is >0 and <=MaxNameLength &&
        name==name.Trim() && !name.Any(char.IsControl);
    internal Feature? BeforeProtection { get; init; }
}

// Structural changes can depend on an earlier accepted map. Retain only
// geometry, never a chain of live solver sessions, previews or input events.
internal enum Change { Binding, Protection, Target, Modes, Split, Reset, Radius, Conversion, Removal, Unlock, Unbind, Refine, Rebind }
internal sealed record GeometryChange(Change Kind,int Id,Trace? Trace=null,double? Value=null,int? Part=null)
{
    // Runtime-only baseline for cancelling redundant mode changes, never serialized.
    internal Trace? BeforeModes { get; init; }
}

// Snapshots share read-only pixels and maps. Forked solves must run serially.
public sealed class Session
{
    public Photo Photo { get; }
    public ImmutableArray<Feature> Features { get; }
    private readonly BezierSession engine;
    private readonly byte[]? pixels;
    internal ImmutableList<GeometryChange> Geometry { get; private init; }=[];
    public ReadOnlySpan<byte> Pixels => pixels==null ? Photo.Original : pixels;
    public Mapping Map => engine.Current;
    public void ValidateFinal(CancellationToken token=default) => engine.ValidateFinal(token);
    // The solver appends new bindings. Rows keep their original order across rebinds.
    private int EngineIndex(int id)
    {
        var feature=Features[id];
        if (feature.Unbound) throw new ArgumentException("Bind this curve first.");
        return Features.Count(f=>!f.Unbound && f.BindingOrder<feature.BindingOrder);
    }

    public Point Source(int id,int part,double t)
    {
        var trace=Features[id].Path;
        if (trace.Knots.IsEmpty) return engine.SourceAt(EngineIndex(id),part,t);
        var u=trace.Knot(part)+(trace.Knot(part+1)-trace.Knot(part))*t;
        int i=Math.Min((int)u,(int)trace.Knots[^1]-1);
        return engine.SourceAt(EngineIndex(id),i,u-i);
    }
    public int Preparations => engine.Preparations;
    public double ErrorBound => engine.ErrorBound;
    public bool Approximate => ErrorBound>.05;
    public double PreviewLimit => .5*Math.Min((double)Photo.Width/Photo.RasterWidth,
        (double)Photo.Height/Photo.RasterHeight);
    public Session(Photo photo):this(photo,[],Create(photo,[]),null) {}

    private static BezierSession Create(Photo p,ImmutableArray<Feature> guards)
    {
        int shortSide=Math.Min(p.Width,p.Height);
        int longSide=Math.Max(p.Width,p.Height);
        // Cubic interpolation error grows with squared pitch. Increase the
        // grid density with image size, independently of binding order.
        double cells=Math.Clamp(4*Math.Sqrt(longSide),100,240);
        int step=Math.Max(1,(int)Math.Ceiling(longSide/cells));
        // Choose odd spacing to avoid automatic recursive halving on panoramas.
        step |= 1;
        if (shortSide<2*step) throw new ArgumentException("Image is too narrow for this preview mesh.");
        return new(p.Width,p.Height,step,guards.Where(f=>!f.Unbound).OrderBy(f=>f.BindingOrder).Select(f=>f.Path.Parts.ToArray()).ToArray());
    }

    private Session(Photo photo,ImmutableArray<Feature> features,BezierSession state,byte[]? rendered,
        ImmutableList<GeometryChange>? geometry=null)
    {
        (Photo,Features,engine,pixels)=(photo,features,state,rendered);
        Geometry=geometry ?? [];
    }

    private ImmutableList<GeometryChange> Append(GeometryChange change)
    {
        // Absolute target updates have the same frozen sources and equations
        // until a different operation intervenes. Keep just the final request.
        if (change.Kind is Change.Target or Change.Refine && Geometry.Count>0 &&
            Geometry[^1].Kind==change.Kind && Geometry[^1].Id==change.Id)
            return Geometry.SetItem(Geometry.Count-1,change);
        return Geometry.Add(change);
    }

    // One checkpoint per accepted session. Keep the exact validated map and
    // frozen correspondences, without retaining rendered pixels or a factor.
    private Checkpoint? checkpoint;
    public Checkpoint Capture() => checkpoint ??= new(this);

    public sealed class Checkpoint
    {
        private readonly Photo photo;
        private readonly ImmutableArray<Feature> features;
        private readonly BezierSession saved;
        private readonly ImmutableList<GeometryChange> geometry;

        internal Checkpoint(Session state)
        {
            photo=state.Photo;
            features=state.Features;
            geometry=state.Geometry;
            saved=state.engine.Fork(retainFactor:false);
        }

        public Mapping Map => saved.Current;
        public Session Restore(Session current,CancellationToken token=default)
        {
            token.ThrowIfCancellationRequested();
            if (current.Photo!=photo) throw new ArgumentException("History belongs to another photo.");
            if (current.checkpoint==this) return current;
            var output=Map.Identity ? null : Map==current.Map ? current.pixels : photo.Render(Map,token);
            token.ThrowIfCancellationRequested();
            return new Session(photo,features,saved,output,geometry) { checkpoint=this };
        }
    }

    public Session Bind(Trace path,bool protect=false,CancellationToken token=default,string? name=null)
    {
        token.ThrowIfCancellationRequested();
        if (!path.Knots.IsEmpty) path=path with { Knots=[] };
        int id=Geometry.Count+1;
        if (name!=null && !Feature.ValidName(name)) throw new ArgumentException("Invalid curve name.");
        var next=Features.Add(new Feature(path,protect,SourceTrace(path,token)){Id=id,BindingOrder=id,Name=name});
        var geometry=Append(new(protect?Change.Protection:Change.Binding,id,path));
        if (protect && engine.InitialOnly)
            return new(Photo,next,Create(Photo,next),pixels,geometry);
        var candidate=engine.Fork();
        var parts=path.Parts.ToArray();
        if (protect) candidate.ProtectPreview(parts,token);
        else candidate.Bind(parts,token:token);
        return new(Photo,next,candidate,pixels,geometry);
    }

    public Session PrepareEdit(CancellationToken token=default)
    {
        var candidate=engine.Fork();
        candidate.PrepareEdit(token);
        return new(Photo,Features,candidate,pixels,Geometry);
    }

    public Session Edit(int id,Trace path,CancellationToken token=default,bool allowApproximation=true)
        => EditCore(id,path,token,allowApproximation,false);

    internal Session ReplayModes(int id,Trace path,CancellationToken token)
        => EditCore(id,path,token,true,true);

    private Session EditCore(int id,Trace path,CancellationToken token,bool allowApproximation,bool replay)
    {
        token.ThrowIfCancellationRequested();
        if (Features[id].Unbound) return Refine(id,path);
        var feature=Movable(id);
        if (allowApproximation && feature.Path.Parts.AsSpan().SequenceEqual(path.Parts.AsSpan()) &&
            feature.Path.Knots.AsSpan().SequenceEqual(path.Knots.AsSpan()))
        {
            if (EditHistory.Same(feature.Path,path)) return this;
            // Mode-only commands have no solver effect. Only compact the trailing run,
            // so no binding ID (derived from its record position) can move. During
            // replay preserve every record, including old consecutive mode changes.
            var records=Geometry;
            var before=feature.Path;
            if (!replay)
            {
                for (int n=records.Count-1;n>=0 && records[n].Kind==Change.Modes;n--)
                {
                    if (records[n].Id!=feature.Id) continue;
                    before=records[n].BeforeModes!;
                    records=records.RemoveAt(n);
                }
            }
            if (!EditHistory.Same(before,path))
                records=records.Add(new(Change.Modes,feature.Id,path){ BeforeModes=before });
            return new(Photo,Features.SetItem(id,feature with { Path=path }),engine,pixels,records);
        }
        return SetTarget(id,path,allowApproximation,token);
    }

    internal Session SetTarget(int id,Trace path,bool allowApproximation,CancellationToken token)
    {
        var feature=Movable(id);
        if (path.Parts.Length<feature.Path.Parts.Length &&
            (path.Knot(0)!=0 || path.Knot(path.Parts.Length)!=feature.Path.Knot(feature.Path.Parts.Length)))
            throw new ArgumentException("Unbind before trimming an endpoint.");
        var candidate=engine.Fork();
        var target=path.Parts.ToArray();
        candidate.SetPreviewTarget(EngineIndex(id),target,allowApproximation?PreviewLimit:.05,token,
            path.Knots.IsEmpty ? null : path.Knots.ToArray());
        return Publish(candidate,Features.SetItem(id,feature with { Path=path }),new(Change.Target,feature.Id,path),token);
    }

    private Feature Movable(int id)
    {
        var f=Features[id];
        if (!f.Visible || f.Protected || f.Unbound) throw new ArgumentException("Select a visible, editable curve.");
        return f;
    }

    private Session Publish(BezierSession candidate,ImmutableArray<Feature> features,GeometryChange change,CancellationToken token)
    {
        var map=candidate.Current;
        var output=map.Identity ? null : map==Map ? pixels : Photo.Render(map,token);
        token.ThrowIfCancellationRequested();
        return new(Photo,features,candidate,output,Append(change));
    }

    public Session Rename(int id,string? name)
    {
        if (name!=null && !Feature.ValidName(name)) throw new ArgumentException("Invalid curve name.");
        if (Features[id].Name==name) return this;
        return new(Photo,Features.SetItem(id,Features[id] with { Name=name }),engine,pixels,Geometry);
    }

    public Session ToggleVisibility(int id) => new(Photo,Features.SetItem(id,
        Features[id] with { Visible=!Features[id].Visible }),engine,pixels,Geometry);

    public Session Insert(int id,int part,double t)
    {
        if (Features[id].Unbound) return Refine(id,Features[id].Path.Insert(part,t));
        var f=Movable(id);
        // Pure reparameterization. Keep the exact current map and rows.
        return new(Photo,Features.SetItem(id,f with { Path=f.Path.Insert(part,t) }),engine,pixels,
            Append(new(Change.Split,f.Id,Value:t,Part:part)));
    }

    public Session Reset(int id,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        var f=Movable(id);
        if (f.Path==f.SourcePath) return this;
        var next=engine.Fork();
        next.ResetTarget(EngineIndex(id),PreviewLimit,token);
        return Publish(next,Features.SetItem(id,f with { Path=f.SourcePath }),new(Change.Reset,f.Id),token);
    }

    public Session SetRadius(int id,double? radius,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        var f=Movable(id);
        if (f.Radius==radius) return this;
        var next=engine.WithRadius(EngineIndex(id),radius,PreviewLimit,token);
        return Publish(next,Features.SetItem(id,f with { Radius=radius }),new(Change.Radius,f.Id,Value:radius),token);
    }

    public Session Delete(int id,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        var remaining=Features.RemoveAt(id);
        if (remaining.IsEmpty) return new(Photo);
        var change=new GeometryChange(Change.Removal,Features[id].Id);
        if (Features[id].Unbound) return new(Photo,remaining,engine,pixels,Append(change));
        if (engine.InitialOnly || remaining.All(f=>f.Unbound)) return new(Photo,remaining,Create(Photo,remaining),null,Append(change));
        return Publish(engine.Without(EngineIndex(id),PreviewLimit,token),remaining,change,token);
    }

    public Session Unbind(int id,CancellationToken token=default)
    {
        var f=Features[id];
        if (f.Unbound) throw new ArgumentException("Curve is already unbound.");
        var released=Delete(id,token);
        var path=f.Path with { Knots=[] };
        var loose=new Feature(path,false,path,f.Visible)
            { Id=f.Id,Name=f.Name,Unbound=true,WasProtected=f.Protected };
        return new(Photo,Features.SetItem(id,loose),released.engine,released.pixels,Append(new(Change.Unbind,f.Id)));
    }

    internal Session Refine(int id,Trace path)
    {
        var f=Features[id];
        if (!f.Unbound) throw new ArgumentException("Unbind before refining the trace.");
        path=path with { Knots=[] };
        return new(Photo,Features.SetItem(id,f with { Path=path,SourcePath=path }),engine,pixels,
            Append(new(Change.Refine,f.Id,path)));
    }

    public Session Rebind(int id,CancellationToken token=default)
    {
        var f=Features[id];
        if (!f.Unbound) throw new ArgumentException("Curve is already bound.");
        var bound=Bind(f.Path,token:token,name:f.Name);
        var moving=bound.Features[^1] with { Id=f.Id,Visible=f.Visible };
        return new(Photo,Features.SetItem(id,moving),bound.engine,pixels,Append(new(Change.Rebind,f.Id)));
    }

    public Session Protect(int id,CancellationToken token=default)
    {
        var f=Features[id];
        var path=f.Path with { Knots=[] };
        var next=engine.AsProtection(EngineIndex(id),path.Parts.ToArray(),token);
        var locked=new Feature(path,true,SourceTrace(path,token),f.Visible){Id=f.Id,BindingOrder=f.BindingOrder,Name=f.Name,BeforeProtection=f};
        return Publish(next,Features.SetItem(id,locked),
            new(Change.Conversion,f.Id),token);
    }

    public Session Unlock(int id,CancellationToken token=default)
    {
        var f=Features[id];
        var (next,restored)=engine.AsBinding(EngineIndex(id),token);
        var moving=restored ? f.BeforeProtection! with { Visible=f.Visible,Name=f.Name } :
            new Feature(f.Path,false,SourceTrace(f.Path,token),f.Visible,f.BeforeProtection?.Radius){Id=f.Id,BindingOrder=f.BindingOrder,Name=f.Name};
        return Publish(next,Features.SetItem(id,moving),new(Change.Unlock,f.Id),token);
    }

    // Editable display of a preview binding's inverse. The engine keeps
    // the exact inverse for source queries, hard rows and zero-motion reset.
    private Trace SourceTrace(Trace path,CancellationToken token)
    {
        if (Map.Identity) return path;
        var parts=ImmutableArray.CreateBuilder<Cubic>();
        var knots=ImmutableArray.CreateBuilder<double>();
        knots.Add(0);
        void Fit(int i,double a,double b,int depth)
        {
            token.ThrowIfCancellationRequested();
            Point At(double t)=>Map.Inverse(path.Parts[i].At(a+(b-a)*t));
            var p=At(0);
            var q=At(1);
            var x=At(1.0/3)*27-p*8-q;
            var y=At(2.0/3)*27-p-q*8;
            var c=new Cubic(p,(x*2-y)*(1.0/18),(y*2-x)*(1.0/18),q);
            if (depth<12 && Enumerable.Range(1,15).Any(j=>(At(j/16.0)-c.At(j/16.0)).Length>.01))
            {
                Fit(i,a,(a+b)/2,depth+1);
                Fit(i,(a+b)/2,b,depth+1);
                return;
            }
            parts.Add(c);
            knots.Add(i+b);
        }
        for (int i=0;i<path.Parts.Length;i++) Fit(i,0,1,0);
        var modes=knots.Select(u=>u==Math.Floor(u)?path.Mode((int)u):Tangent.Auto).ToImmutableArray();
        return new(parts.ToImmutable()){Knots=knots.ToImmutable(),Modes=modes};
    }
}
