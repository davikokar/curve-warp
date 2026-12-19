using System.Runtime.CompilerServices;
using CurveWarp.Deformation;
using CurveWarp.Geometry;

namespace CurveWarp.Imaging;

public enum Interpolation { CatmullRom, Bilinear, Mitchell, Lanczos3 }

// The renderer admits only byte and ushort. The JIT folds the type check and
// same-size bit casts, avoiding generic numeric conversion calls at each tap.
internal static class RgbSample<T> where T : unmanaged
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double Read(T value) => typeof(T)==typeof(byte)
        ? Unsafe.BitCast<T,byte>(value) : Unsafe.BitCast<T,ushort>(value);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Round(double value) => typeof(T)==typeof(byte)
        ? Unsafe.BitCast<byte,T>((byte)Math.Clamp(Math.Round(value),0,255))
        : Unsafe.BitCast<ushort,T>((ushort)Math.Clamp(Math.Round(value),0,65535));

    // Nonnegative bilinear weights already keep the result in range.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Bilinear(double value) => typeof(T)==typeof(byte)
        ? Unsafe.BitCast<byte,T>((byte)Math.Round(value))
        : Unsafe.BitCast<ushort,T>((ushort)Math.Round(value));
}

public static class FinalRenderer
{
    private const int Size=128;

    // Source stays read-only for the call. Identity returns the source itself.
    public static T[] Render<T>(Mapping map,T[] source,CancellationToken token=default,
        Action<int>? progress=null,int workers=0,Interpolation method=Interpolation.CatmullRom,bool antiAlias=true,bool alpha=false)
        where T : unmanaged, IEquatable<T>
        => RenderRegion(map,source,0,0,map.Width,map.Height,token,progress,workers,method,antiAlias,alpha);

    // Half-open output rectangle in original pixels. Sampling always sees the entire source.
    public static T[] RenderRegion<T>(Mapping map,T[] source,int leftEdge,int topEdge,int width,int height,
        CancellationToken token=default,Action<int>? progress=null,int workers=0,
        Interpolation method=Interpolation.CatmullRom,bool antiAlias=true,bool alpha=false,T[]? destination=null)
        where T : unmanaged, IEquatable<T>
    {
        token.ThrowIfCancellationRequested();
        if (typeof(T)!=typeof(byte) && typeof(T)!=typeof(ushort)) throw new NotSupportedException("Expected RGB8 or RGB16.");
        if (!Enum.IsDefined(method)) throw new ArgumentOutOfRangeException(nameof(method));
        int w=map.Width,h=map.Height;
        int channels=alpha ? 4 : 3;
        if (source.Length!=checked(w*h*channels)) throw new ArgumentException("Unexpected source channel count.");
        if (width<=0 || height<=0 || leftEdge<0 || topEdge<0 || leftEdge>w-width || topEdge>h-height)
            throw new ArgumentOutOfRangeException(nameof(width),"Region must lie inside the photograph.");
        // Strip callers reuse a separate buffer. Only the requested prefix is written.
        if (destination==null && map.Identity && width==w && height==h) return source;
        if (destination==source || destination!=null && destination.Length<width*height*channels)
            throw new ArgumentException("Expected independent region storage.",nameof(destination));
        var output=destination ?? new T[width*height*channels];
        if (map.Identity)
        {
            for (int row=0;row<height;row++)
            {
                token.ThrowIfCancellationRequested();
                source.AsSpan(channels*((topEdge+row)*w+leftEdge),channels*width).CopyTo(output.AsSpan(row*width*channels));
            }
            return output;
        }
        int columns=(width+Size-1)/Size, rows=(height+Size-1)/Size;
        var bins=new List<int>[checked(columns*rows)];
        var faces=map.Triangles().ToArray();
        for (int i=0;i<faces.Length;i++)
        {
            token.ThrowIfCancellationRequested();
            var (src,dst)=faces[i];
            double ratio=dst.Area2/src.Area2;
            if (!double.IsFinite(ratio) || ratio<=1e-6) throw new ArithmeticException("Invalid final triangle.");
            var (left,top,right,bottom)=Bounds(dst,w,h);
            if (right<leftEdge || bottom<topEdge || left>=leftEdge+width || top>=topEdge+height) continue;
            for (int y=Math.Max(0,top-topEdge)/Size;y<=Math.Min(height-1,bottom-topEdge)/Size;y++)
            for (int x=Math.Max(0,left-leftEdge)/Size;x<=Math.Min(width-1,right-leftEdge)/Size;x++)
                (bins[y*columns+x]??=[]).Add(i);
        }
        int completed=0,percent=0;
        var options=new ParallelOptions { CancellationToken=token,
            MaxDegreeOfParallelism=workers==0 ? Math.Clamp(Environment.ProcessorCount-1,1,12) : workers };
        Parallel.For(0,bins.Length,options,index=>
        {
            int x0=leftEdge+index%columns*Size,y0=topEdge+index/columns*Size;
            int x1=Math.Min(leftEdge+width,x0+Size),y1=Math.Min(topEdge+height,y0+Size);
            Span<bool> seen=stackalloc bool[Size*Size];
            seen.Clear();
            int count=0;
            // Each tile visits faces in the same order as the preview, including shared edges.
            foreach (int i in bins[index] ?? throw new ArithmeticException("Empty output tile."))
            {
                token.ThrowIfCancellationRequested();
                var (src,dst)=faces[i];
                var (left,top,right,bottom)=Bounds(dst,w,h);
                bool stationary=src==dst;
                var footprint=antiAlias && !stationary ? AdaptiveFootprint.Create(src,dst,method) : default;
                for (int y=Math.Max(top,y0);y<=Math.Min(bottom,y1-1);y++)
                {
                    if (footprint.Active) token.ThrowIfCancellationRequested();
                    for (int x=Math.Max(left,x0);x<=Math.Min(right,x1-1);x++)
                    {
                        int local=(y-y0)*Size+x-x0;
                        if (seen[local]) continue;
                        var (u,v)=dst.Coordinates(new(x+.5,y+.5));
                        if (u< -1e-10 || v< -1e-10 || u+v>1+1e-10) continue;
                        seen[local]=true;
                        count++;
                        int offset=channels*((y-topEdge)*width+x-leftEdge);
                        var pixel=output.AsSpan(offset,channels);
                        var p=src.At(u,v);
                        if (stationary || (Math.Abs(p.X-x-.5)<1e-9 && Math.Abs(p.Y-y-.5)<1e-9))
                            source.AsSpan(channels*(y*w+x),channels).CopyTo(pixel);
                        else if (footprint.Active) footprint.Sample(source,w,h,p,pixel,method);
                        else if (!alpha && method==Interpolation.CatmullRom) Sample(source,w,h,p,pixel);
                        else if (method==Interpolation.Bilinear) Renderer.Sample(source,w,h,p,Sampling.Bilinear,pixel);
                        else Filter(source,w,h,p,pixel,method);
                    }
                }
            }
            if (count!=(x1-x0)*(y1-y0)) throw new ArithmeticException("Incomplete output tile.");
            if (progress!=null) lock (bins)
            {
                int next=++completed*100/bins.Length;
                if (next>percent) progress(percent=next);
            }
        });
        token.ThrowIfCancellationRequested();
        return output;
    }

    private static (int,int,int,int) Bounds(Triangle t,int w,int h) => (
        Math.Max(0,(int)Math.Min(t.A.X,Math.Min(t.B.X,t.C.X))),
        Math.Max(0,(int)Math.Min(t.A.Y,Math.Min(t.B.Y,t.C.Y))),
        Math.Min(w-1,(int)Math.Max(t.A.X,Math.Max(t.B.X,t.C.X))),
        Math.Min(h-1,(int)Math.Max(t.A.Y,Math.Max(t.B.Y,t.C.Y))));

    // Catmull-Rom on encoded samples. Extend edge samples, clip only after both axes.
    private static double Cubic(double a,double b,double c,double d,double t) =>
        b+.5*t*((c-a)+t*((2*a-5*b+4*c-d)+t*(3*(b-c)+d-a)));

    // Mitchell-Netravali B=C=1/3, or normalized three-lobe windowed sinc.
    private static void Weights(Span<double> weights,double fraction,Interpolation method)
    {
        double sum=0;
        for (int k=0;k<weights.Length;k++)
        {
            double d=Math.Abs(k+1-weights.Length/2-fraction);
            double value=AdaptiveFootprint.Weight(d,method);
            weights[k]=value;
            sum+=value;
        }
        for (int k=0;k<weights.Length;k++) weights[k]/=sum;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Filter<T>(T[] data,int w,int h,Point p,Span<T> pixel,Interpolation method)
        where T : unmanaged, IEquatable<T>
    {
        int n=method==Interpolation.Lanczos3 ? 6 : 4;
        double x=Math.Clamp(p.X-.5,0,w-1),y=Math.Clamp(p.Y-.5,0,h-1);
        Span<double> wx=stackalloc double[n],wy=stackalloc double[n];
        Weights(wx,x-(int)x,method);
        Weights(wy,y-(int)y,method);
        Span<int> columns=stackalloc int[n];
        for (int i=0;i<n;i++) columns[i]=pixel.Length*Math.Clamp((int)x+i+1-n/2,0,w-1);
        if (pixel.Length==4)
        {
            AlphaSum<T> sum=default;
            for (int j=0;j<n;j++)
            {
                int row=4*w*Math.Clamp((int)y+j+1-n/2,0,h-1);
                for (int i=0;i<n;i++) sum.Add(data,row+columns[i],wx[i]*wy[j]);
            }
            sum.Write(pixel,1);
            return;
        }
        double r=0,g=0,b=0;
        for (int j=0;j<n;j++)
        {
            int row=3*w*Math.Clamp((int)y+j+1-n/2,0,h-1);
            double red=0,green=0,blue=0;
            for (int i=0;i<n;i++)
            {
                int index=row+columns[i];
                red+=wx[i]*RgbSample<T>.Read(data[index]);
                green+=wx[i]*RgbSample<T>.Read(data[index+1]);
                blue+=wx[i]*RgbSample<T>.Read(data[index+2]);
            }
            r+=wy[j]*red;
            g+=wy[j]*green;
            b+=wy[j]*blue;
        }
        pixel[0]=RgbSample<T>.Round(r);
        pixel[1]=RgbSample<T>.Round(g);
        pixel[2]=RgbSample<T>.Round(b);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Sample<T>(T[] data,int w,int h,Point p,Span<T> pixel)
        where T : unmanaged, IEquatable<T>
    {
        double x=Math.Clamp(p.X-.5,0,w-1),y=Math.Clamp(p.Y-.5,0,h-1);
        int i=(int)x,j=(int)y;
        int a=3*Math.Max(0,i-1),b=3*i,c=3*Math.Min(w-1,i+1),d=3*Math.Min(w-1,i+2);
        double u=x-i,v=y-j;
        Span<double> lines=stackalloc double[12];
        for (int r=0;r<4;r++)
        {
            int start=3*w*Math.Clamp(j+r-1,0,h-1);
            for (int k=0;k<3;k++,start++)
                lines[3*r+k]=Cubic(RgbSample<T>.Read(data[start+a]),RgbSample<T>.Read(data[start+b]),
                    RgbSample<T>.Read(data[start+c]),RgbSample<T>.Read(data[start+d]),u);
        }
        for (int k=0;k<3;k++)
            pixel[k]=RgbSample<T>.Round(Cubic(lines[k],lines[k+3],lines[k+6],lines[k+9],v));
    }
}
