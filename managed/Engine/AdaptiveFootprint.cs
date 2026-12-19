using System.Runtime.CompilerServices;
using CurveWarp.Geometry;

namespace CurveWarp.Imaging;

// Inverse of the source-space filter stretch. Zero extent selects the original point sampler.
internal readonly record struct AdaptiveFootprint(double XX,double XY,double YY,double ExtentX,double ExtentY)
{
    public bool Active => ExtentX>0;

    private static double Stretch(double scale)
    {
        // Leave ordinary bends alone, then ease into the full footprint.
        double t=Math.Clamp((scale-1.25)*4,0,1);
        return 1+(Math.Min(scale,8)-1)*t*t*(3-2*t);
    }

    public static AdaptiveFootprint Create(Triangle src,Triangle dst,Interpolation method)
    {
        // Columns of J = derivative of the inverse affine map in original px per output px.
        var u=dst.B-dst.A;
        var v=dst.C-dst.A;
        var s=src.B-src.A;
        var t=src.C-src.A;
        var x=(s*v.Y-t*u.Y)*(1/dst.Area2);
        var y=(t*u.X-s*v.X)*(1/dst.Area2);
        // Eigenvectors of J J^T give the compression axes in the source photograph.
        double a=x.X*x.X+y.X*y.X,b=x.X*x.Y+y.X*y.Y,d=x.Y*x.Y+y.Y*y.Y;
        double spread=double.Hypot(a-d,2*b);
        double major=Stretch(Math.Sqrt((a+d+spread)*.5));
        if (major==1) return default;
        double minor=Stretch(Math.Sqrt(Math.Max(0,(a+d-spread)*.5)));
        double angle=.5*Math.Atan2(2*b,a-d);
        var (sn,cs)=Math.SinCos(angle);
        double c=cs*cs,f=sn*sn,g=sn*cs;
        int radius=method switch { Interpolation.Bilinear=>1, Interpolation.Lanczos3=>3, _=>2 };
        double off=Math.Abs(g*(major-minor));
        return new(c/major+f/minor,g*(1/major-1/minor),f/major+c/minor,
            radius*(c*major+f*minor+off),radius*(f*major+c*minor+off));
    }

    internal static double Weight(double distance,Interpolation method)
    {
        double d=Math.Abs(distance);
        if (method==Interpolation.Bilinear) return Math.Max(0,1-d);
        if (method==Interpolation.Lanczos3)
        {
            if (d>=3) return 0;
            double a=Math.PI*d;
            return d==0 ? 1 : 3*Math.Sin(a)*Math.Sin(a/3)/(a*a);
        }
        if (d>=2) return 0;
        if (method==Interpolation.Mitchell)
            return (d<1 ? 16+d*d*(-36+21*d) : 32+d*(-60+d*(36-7*d)))/18;
        return d<1 ? 1+d*d*(1.5*d-2.5) : (2-d)*(2-d)*(.5-.5*d);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Sample<T>(T[] data,int w,int h,Point p,Span<T> pixel,Interpolation method)
        where T : unmanaged, IEquatable<T>
    {
        double x=Math.Clamp(p.X-.5,0,w-1),y=Math.Clamp(p.Y-.5,0,h-1);
        int left=(int)Math.Ceiling(x-ExtentX),right=(int)Math.Floor(x+ExtentX);
        int top=(int)Math.Ceiling(y-ExtentY),bottom=(int)Math.Floor(y+ExtentY);
        AlphaSum<T> alpha=default;
        double sum=0,r=0,g=0,b=0;
        for (int j=top;j<=bottom;j++)
        {
            int row=pixel.Length*w*Math.Clamp(j,0,h-1);
            double dy=j-y;
            for (int i=left;i<=right;i++)
            {
                double dx=i-x;
                double wx=Weight(XX*dx+XY*dy,method);
                if (wx==0) continue;
                double weight=wx*Weight(XY*dx+YY*dy,method);
                if (weight==0) continue;
                int k=row+pixel.Length*Math.Clamp(i,0,w-1);
                sum+=weight;
                if (pixel.Length==4)
                {
                    alpha.Add(data,k,weight);
                    continue;
                }
                r+=weight*RgbSample<T>.Read(data[k]);
                g+=weight*RgbSample<T>.Read(data[k+1]);
                b+=weight*RgbSample<T>.Read(data[k+2]);
            }
        }
        if (!(sum>0) || !double.IsFinite(sum)) throw new ArithmeticException("Invalid filter footprint.");
        if (pixel.Length==4)
        {
            alpha.Write(pixel,sum);
            return;
        }
        pixel[0]=RgbSample<T>.Round(r/sum);
        pixel[1]=RgbSample<T>.Round(g/sum);
        pixel[2]=RgbSample<T>.Round(b/sum);
    }
}
