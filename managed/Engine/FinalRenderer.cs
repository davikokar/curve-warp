using CurveWarp.Deformation;
using CurveWarp.Geometry;

namespace CurveWarp.Imaging;

public static class FinalRenderer
{
    private const int Size=128;

    // Source stays read-only for the call. Identity returns the source itself.
    public static byte[] Render(Mapping map,byte[] source,CancellationToken token=default,
        Action<int>? progress=null,int workers=0)
    {
        token.ThrowIfCancellationRequested();
        int w=map.Width,h=map.Height;
        if (source.Length!=checked(w*h*3)) throw new ArgumentException("Expected original RGB8 pixels.");
        if (map.Identity) return source;
        var output=new byte[source.Length];
        int columns=(w+Size-1)/Size, rows=(h+Size-1)/Size;
        var bins=new List<int>[checked(columns*rows)];
        var faces=map.Triangles().ToArray();
        for (int i=0;i<faces.Length;i++)
        {
            token.ThrowIfCancellationRequested();
            var (src,dst)=faces[i];
            double ratio=dst.Area2/src.Area2;
            if (!double.IsFinite(ratio) || ratio<=1e-6) throw new ArithmeticException("Invalid final triangle.");
            var (left,top,right,bottom)=Bounds(dst,w,h);
            for (int y=top/Size;y<=bottom/Size;y++)
            for (int x=left/Size;x<=right/Size;x++)
                (bins[y*columns+x]??=[]).Add(i);
        }
        int completed=0,percent=0;
        var options=new ParallelOptions { CancellationToken=token,
            MaxDegreeOfParallelism=workers==0 ? Math.Clamp(Environment.ProcessorCount-1,1,12) : workers };
        Parallel.For(0,bins.Length,options,index=>
        {
            int x0=index%columns*Size,y0=index/columns*Size;
            int x1=Math.Min(w,x0+Size),y1=Math.Min(h,y0+Size);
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
                for (int y=Math.Max(top,y0);y<=Math.Min(bottom,y1-1);y++)
                for (int x=Math.Max(left,x0);x<=Math.Min(right,x1-1);x++)
                {
                    int local=(y-y0)*Size+x-x0;
                    if (seen[local]) continue;
                    var (u,v)=dst.Coordinates(new(x+.5,y+.5));
                    if (u< -1e-10 || v< -1e-10 || u+v>1+1e-10) continue;
                    seen[local]=true;
                    count++;
                    int offset=3*(y*w+x);
                    if (stationary) source.AsSpan(offset,3).CopyTo(output.AsSpan(offset,3));
                    else Sample(source,w,h,src.At(u,v),output.AsSpan(offset,3));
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
