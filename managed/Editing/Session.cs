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
    internal byte[] Render(Mapping map,int padding,CancellationToken token) =>
        Renderer.RenderPreview(map,original,RasterWidth,RasterHeight,token:token,padding:padding);
}

public sealed record Feature(Trace Path,bool Protected);

// Keep all editing queries in original image coordinates, even when the
// numerical domain includes a margin outside the photo.
public readonly record struct PhotoMap(Mapping Domain,Point Offset)
{
    public bool Identity => Domain.Identity;
    public double MinimumAreaRatio => Domain.MinimumAreaRatio;
    public double MaximumAreaRatio => Domain.MaximumAreaRatio;
    public Point Forward(Point p) => Domain.Forward(p+Offset)-Offset;
    public Point Inverse(Point p) => Domain.Inverse(p+Offset)-Offset;
}

// Snapshots share read-only pixels and maps. Forked solves must run serially.
public sealed class Session
{
    public Photo Photo { get; }
    public ImmutableArray<Feature> Features { get; }
    private readonly BezierSession engine;
    private readonly byte[]? pixels;
    public ReadOnlySpan<byte> Pixels => pixels==null ? Photo.Original : pixels;
    private int Padding => (engine.Current.Width-Photo.Width)/2;
    private Point Offset => new(Padding,Padding);
    public bool MovingEdges => Padding>0;
    public PhotoMap Map => new(engine.Current,Offset);
    public Point Source(int id,int part,double t) => engine.SourceAt(id,part,t)-Offset;
    public int Preparations => engine.Preparations;
    public double ErrorBound => engine.ErrorBound;
    public bool Approximate => ErrorBound>.05;
    public double PreviewLimit => .5*Math.Min((double)Photo.Width/Photo.RasterWidth,
        (double)Photo.Height/Photo.RasterHeight);
    public bool CanChangeEdges => Features.All(f=>f.Protected);

    public Session(Photo photo):this(photo,[],Create(photo,[],false),null) {}

    private static Cubic[] InDomain(Trace path,Point offset) =>
        offset==default ? path.Parts.ToArray() : path.Transform(q=>q+offset).Parts.ToArray();

    private static BezierSession Create(Photo p,ImmutableArray<Feature> guards,bool movingEdges)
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
        int pad=movingEdges ? (int)Math.Ceiling(shortSide/(7.0*step))*step : 0;
        var paths=guards.Select(f=>InDomain(f.Path,new(pad,pad))).ToArray();
        return new(checked(p.Width+2*pad),checked(p.Height+2*pad),step,paths);
    }

    private Session(Photo photo,ImmutableArray<Feature> features,BezierSession state,byte[]? rendered)
        => (Photo,Features,engine,pixels)=(photo,features,state,rendered);

    public Session Bind(Trace path,bool protect=false,CancellationToken token=default,bool? movingEdges=null)
    {
        token.ThrowIfCancellationRequested();
        bool move=movingEdges ?? MovingEdges;
        if (move!=MovingEdges && !CanChangeEdges)
            throw new InvalidOperationException("Choose the edge setting before binding the first moving curve.");
        if (move && path.Controls().Any(c=>c.Position.X<0 || c.Position.X>Photo.Width ||
            c.Position.Y<0 || c.Position.Y>Photo.Height))
            throw new ArgumentException("Keep source controls inside the photograph.");
        var next=Features.Add(new(path,protect));
        if (protect && CanChangeEdges)
            return new(Photo,next,Create(Photo,next,move),pixels);
        var candidate=move==MovingEdges ? engine.Fork() : Create(Photo,Features,move);
        int pad=(candidate.Current.Width-Photo.Width)/2;
        var parts=InDomain(path,new(pad,pad));
        if (pad>0 && !candidate.Current.Identity)
            foreach (var part in parts) candidate.Current.CheckInverseInset(part,pad,token);
        if (protect) candidate.ProtectPreview(parts,token);
        else candidate.Bind(parts,token:token);
        return new(Photo,next,candidate,pixels);
    }

    public Session Edit(int id,Trace path,CancellationToken token=default,bool allowApproximation=false)
    {
        var candidate=engine.Fork();
        var target=InDomain(path,Offset);
        var map=allowApproximation
            ? candidate.SetPreviewTarget(id,target,PreviewLimit,token)
            : candidate.SetTarget(id,target,token);
        var output=map.Identity ? null : Photo.Render(map,Padding,token);
        token.ThrowIfCancellationRequested();
        return new(Photo,Features.SetItem(id,new(path,false)),candidate,output);
    }
}
