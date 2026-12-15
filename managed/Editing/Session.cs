using System.Collections.Immutable;
using CurveWarp.Deformation;
using CurveWarp.Geometry;
using CurveWarp.Imaging;

namespace CurveWarp.Editing;

public sealed class Photo(int width,int height,int rasterWidth,int rasterHeight,ReadOnlySpan<byte> pixels,
    ImmutableArray<byte> encodedOriginal=default)
{
    public ImmutableArray<byte> EncodedOriginal { get; }=encodedOriginal;
    private readonly byte[] original = pixels.Length==checked(rasterWidth*rasterHeight*3)
        ? pixels.ToArray() : throw new ArgumentException("Expected packed RGB8.");
    public int Width { get; }=width;
    public int Height { get; }=height;
    public int RasterWidth { get; }=rasterWidth;
    public int RasterHeight { get; }=rasterHeight;
    public ReadOnlySpan<byte> Original => original;
    internal byte[] Render(Mapping map,CancellationToken token) =>
        Renderer.RenderPreview(map,original,RasterWidth,RasterHeight,token:token);
}

public sealed record Feature(Trace Path,bool Protected);

// Snapshots share read-only pixels and maps. Forked solves must run serially.
public sealed class Session
{
    public Photo Photo { get; }
    public ImmutableArray<Feature> Features { get; }
    private readonly BezierSession engine;
    private readonly byte[]? pixels;
    public ReadOnlySpan<byte> Pixels => pixels==null ? Photo.Original : pixels;
    public Mapping Map => engine.Current;
    public Point Source(int id,int part,double t) => engine.SourceAt(id,part,t);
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
        return new(p.Width,p.Height,step,guards.Select(f=>f.Path.Parts.ToArray()).ToArray());
    }

    private Session(Photo photo,ImmutableArray<Feature> features,BezierSession state,byte[]? rendered)
        => (Photo,Features,engine,pixels)=(photo,features,state,rendered);

    // One checkpoint per accepted session. Keep the exact validated map and
    // frozen correspondences, without retaining rendered pixels or a factor.
    private Checkpoint? checkpoint;
    public Checkpoint Capture() => checkpoint ??= new(this);

    public sealed class Checkpoint
    {
        private readonly Photo photo;
        private readonly ImmutableArray<Feature> features;
        private readonly BezierSession saved;

        internal Checkpoint(Session state)
        {
            photo=state.Photo;
            features=state.Features;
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
            return new Session(photo,features,saved,output) { checkpoint=this };
        }
    }

    public Session Bind(Trace path,bool protect=false,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        var next=Features.Add(new(path,protect));
        if (protect && Features.All(f=>f.Protected))
            return new(Photo,next,Create(Photo,next),pixels);
        var candidate=engine.Fork();
        var parts=path.Parts.ToArray();
        if (protect) candidate.ProtectPreview(parts,token);
        else candidate.Bind(parts,token:token);
        return new(Photo,next,candidate,pixels);
    }

    public Session Edit(int id,Trace path,CancellationToken token=default,bool allowApproximation=true)
    {
        var candidate=engine.Fork();
        var target=path.Parts.ToArray();
        var map=allowApproximation
            ? candidate.SetPreviewTarget(id,target,PreviewLimit,token)
            : candidate.SetTarget(id,target,token);
        var output=map.Identity ? null : Photo.Render(map,token);
        token.ThrowIfCancellationRequested();
        return new(Photo,Features.SetItem(id,new(path,false)),candidate,output);
    }
}
