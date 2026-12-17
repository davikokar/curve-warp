using CurveWarp.Deformation;
using CurveWarp.Geometry;

namespace CurveWarp.Imaging;

public enum Interpolation { CatmullRom, Bilinear, Mitchell, Lanczos3 }

public static class FinalRenderer
{
    private const int Size=128;

    // Source stays read-only for the call. Identity returns the source itself.
    public static byte[] Render(Mapping map,byte[] source,CancellationToken token=default,
        Action<int>? progress=null,int workers=0,Interpolation method=Interpolation.CatmullRom,bool antiAlias=true)
        => RenderRegion(map,source,0,0,map.Width,map.Height,token,progress,workers,method,antiAlias);

    // Half-open output rectangle in original pixels. Sampling always sees the entire source.
    public static byte[] RenderRegion(Mapping map,byte[] source,int leftEdge,int topEdge,int width,int height,
        CancellationToken token=default,Action<int>? progress=null,int workers=0,
        Interpolation method=Interpolation.CatmullRom,bool antiAlias=true)
    {
        token.ThrowIfCancellationRequested();
        if (!Enum.IsDefined(method)) throw new ArgumentOutOfRangeException(nameof(method));
        int w=map.Width,h=map.Height;
        if (source.Length!=checked(w*h*3)) throw new ArgumentException("Expected original RGB8 pixels.");
        if (width<=0 || height<=0 || leftEdge<0 || topEdge<0 || leftEdge>w-width || topEdge>h-height)
            throw new ArgumentOutOfRangeException(nameof(width),"Region must lie inside the photograph.");
        if (map.Identity && width==w && height==h) return source;
        var output=new byte[width*height*3];
        if (map.Identity)
        {
            for (int row=0;row<height;row++)
            {
                token.ThrowIfCancellationRequested();
                source.AsSpan(3*((topEdge+row)*w+leftEdge),3*width).CopyTo(output.AsSpan(row*width*3));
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
                        int offset=3*((y-topEdge)*width+x-leftEdge);
                        var pixel=output.AsSpan(offset,3);
                        var p=src.At(u,v);
                        if (stationary || (Math.Abs(p.X-x-.5)<1e-9 && Math.Abs(p.Y-y-.5)<1e-9))
                            source.AsSpan(3*(y*w+x),3).CopyTo(pixel);
                        else if (footprint.Active) footprint.Sample(source,w,h,p,pixel,method);
                        else if (method==Interpolation.CatmullRom) Sample(source,w,h,p,pixel);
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
    private static void Weights(Span<double> weights,double fraction)
    {
        double sum=0;
        for (int k=0;k<weights.Length;k++)
        {
            double d=Math.Abs(k+1-weights.Length/2-fraction);
            double value=AdaptiveFootprint.Weight(d,weights.Length==4 ? Interpolation.Mitchell : Interpolation.Lanczos3);
            weights[k]=value;
            sum+=value;
        }
        for (int k=0;k<weights.Length;k++) weights[k]/=sum;
    }

    private static void Filter(byte[] data,int w,int h,Point p,Span<byte> pixel,Interpolation method)
    {
        int n=method==Interpolation.Mitchell ? 4 : 6;
        double x=Math.Clamp(p.X-.5,0,w-1),y=Math.Clamp(p.Y-.5,0,h-1);
        Span<double> wx=stackalloc double[n],wy=stackalloc double[n];
        Weights(wx,x-(int)x);
        Weights(wy,y-(int)y);
        Span<int> columns=stackalloc int[n];
        for (int i=0;i<n;i++) columns[i]=3*Math.Clamp((int)x+i+1-n/2,0,w-1);
        double r=0,g=0,b=0;
        for (int j=0;j<n;j++)
        {
            int row=3*w*Math.Clamp((int)y+j+1-n/2,0,h-1);
            double red=0,green=0,blue=0;
            for (int i=0;i<n;i++)
            {
                int index=row+columns[i];
                red+=wx[i]*data[index];
                green+=wx[i]*data[index+1];
                blue+=wx[i]*data[index+2];
            }
            r+=wy[j]*red;
            g+=wy[j]*green;
            b+=wy[j]*blue;
        }
        pixel[0]=(byte)Math.Clamp(Math.Round(r),0,255);
        pixel[1]=(byte)Math.Clamp(Math.Round(g),0,255);
        pixel[2]=(byte)Math.Clamp(Math.Round(b),0,255);
    }

    private static void Sample(byte[] data,int w,int h,Point p,Span<byte> pixel)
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
                lines[3*r+k]=Cubic(data[start+a],data[start+b],data[start+c],data[start+d],u);
        }
        for (int k=0;k<3;k++)
            pixel[k]=(byte)Math.Clamp(Math.Round(Cubic(lines[k],lines[k+3],lines[k+6],lines[k+9],v)),0,255);
    }
}
