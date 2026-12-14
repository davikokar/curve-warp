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
    public bool CanProtect => Features.All(f=>f.Protected);

    public Session(Photo photo):this(photo,[],Create(photo,[]),null) {}

    private static BezierSession Create(Photo p,Cubic[][] guards)
    {
        int shortSide=Math.Min(p.Width,p.Height);
        int step=Math.Max(1,(int)Math.Ceiling(Math.Max(p.Width,p.Height)/100.0));
        // Choose odd spacing to avoid automatic recursive halving on panoramas.
        step |= 1;
        if (shortSide<2*step) throw new ArgumentException("Image is too narrow for this preview mesh.");
        return new(p.Width,p.Height,step,guards);
    }

    private Session(Photo photo,ImmutableArray<Feature> features,BezierSession state,byte[]? rendered)
        => (Photo,Features,engine,pixels)=(photo,features,state,rendered);

    public Session Bind(Trace path,bool protect=false,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        var next=Features.Add(new(path,protect));
        if (protect)
        {
            if (!CanProtect) throw new InvalidOperationException("Protect features before the first moving binding.");
            return new(Photo,next,Create(Photo,next.Select(f=>f.Path.Parts.ToArray()).ToArray()),pixels);
        }
        var candidate=engine.Fork();
        candidate.Bind(path.Parts.ToArray(),token:token);
        return new(Photo,next,candidate,pixels);
    }

    public Session Edit(int id,Trace path,CancellationToken token=default)
    {
        var candidate=engine.Fork();
        var map=candidate.SetTarget(id,path.Parts.ToArray(),token);
        var output=map.Identity ? null : Photo.Render(map,token);
        token.ThrowIfCancellationRequested();
        return new(Photo,Features.SetItem(id,new(path,false)),candidate,output);
    }
}
