using System.Diagnostics;
using CurveWarp.Deformation;
using CurveWarp.Geometry;
using CurveWarp.Imaging;

static class AntiAliasTrial
{
    private const int N=512;

    // Exact central affine compression with a taper to the fixed perimeter.
    private static Mapping Squeeze(double horizontal,double vertical,bool diagonal=false)
    {
        var grid=new Grid(N,N,32);
        return new Mapping(grid,i=>
        {
            var p=grid.Vertex(i)-new Point(256,256);
            double fade=Math.Clamp((224-p.Length)/96,0,1);
            if (diagonal)
                return new Point(1,1)*(.5*(p.X+p.Y)*(1/horizontal-1)*fade);
            return new Point(p.X*(1/horizontal-1),p.Y*(1/vertical-1))*fade;
        });
    }

    private static void Transparency<T>(Mapping map,Interpolation method,T max,T mid)
        where T : unmanaged, IEquatable<T>
    {
        var pixels=new T[N*N*4];
        for (int i=0;i<N*N;i++)
        {
            bool hidden=i%3==0;
            pixels[i*4]=hidden ? default : max;
            pixels[i*4+1]=hidden ? default : mid;
            pixels[i*4+2]=hidden ? max : default;
            pixels[i*4+3]=hidden ? default : (i%2==0 ? max : mid);
        }
        var full=FinalRenderer.Render(map,pixels,method:method,alpha:true);
        var crop=FinalRenderer.RenderRegion(map,pixels,171,143,203,211,workers:1,method:method,alpha:true);
        var unfiltered=FinalRenderer.RenderRegion(map,pixels,171,143,203,211,method:method,alpha:true,antiAlias:false);
        if (crop.SequenceEqual(unfiltered)) throw new Exception("Alpha compression filter inactive.");
        for (int y=0;y<211;y++)
            if (!crop.AsSpan(y*203*4,203*4).SequenceEqual(full.AsSpan(((143+y)*N+171)*4,203*4)))
                throw new Exception("Alpha crop mismatch.");
        for (int y=0;y<N;y++)
            if (!full.AsSpan(y*N*4,32*4).SequenceEqual(pixels.AsSpan(y*N*4,32*4)))
                throw new Exception("Stationary hidden color changed.");
        for (int k=0;k<full.Length;k+=4)
            if (!full[k+3].Equals(default) &&
                (!full[k].Equals(max) || !full[k+1].Equals(mid) || !full[k+2].Equals(default)))
                throw new Exception("Hidden color leaked into a visible sample.");
    }

    public static void Run(string directory)
    {
        // Keep area constant while squeezing one axis and stretching the other.
        var src=new Triangle(default,new(1,0),new(0,1));
        foreach (double scale in new[]{1,1.25,1.2501,1.375,1.5,4,16})
        {
            var dst=new Triangle(default,new(1/scale,0),new(0,scale));
            var f=AdaptiveFootprint.Create(src,dst,Interpolation.CatmullRom);
            if (f.Active!=(scale>1.25)) throw new Exception("Wrong compression threshold.");
            if (!f.Active) continue;
            double expected=scale switch { 1.2501=>1, 1.375=>1.1875, _=>Math.Min(8,scale) };
            if (Math.Abs(1/f.XX-expected)>1e-6 || f.YY!=1 || f.XY!=0)
                throw new Exception("Unexpected directional footprint.");
        }
        string PathFor(string name)=>Path.Combine(directory,name+".rgb");
        var stripes=File.ReadAllBytes(PathFor("stripes"));
        var photo=File.ReadAllBytes(PathFor("photo"));
        var mild=Squeeze(1.1,1);
        var narrow=Squeeze(4,1);
        var diagonal=Squeeze(4,1,true);
        var both=Squeeze(4,4);
        var extreme=Squeeze(16,1);
        var flat=Enumerable.Repeat((byte)132,N*N*3).ToArray();
        foreach (var method in Enum.GetValues<Interpolation>())
        {
            Transparency<byte>(diagonal,method,255,137);
            Transparency<ushort>(diagonal,method,65535,30001);
            var high=Array.ConvertAll(stripes,x=>(ushort)(x*251+17));
            var filtered=FinalRenderer.Render(diagonal,high,method:method);
            var crop=FinalRenderer.RenderRegion(diagonal,high,171,143,203,211,workers:1,method:method);
            if (filtered.SequenceEqual(FinalRenderer.Render(diagonal,high,method:method,antiAlias:false)))
                throw new Exception("RGB16 filtering inactive.");
            for (int y=0;y<211;y++)
                if (!crop.AsSpan(y*203*3,203*3).SequenceEqual(filtered.AsSpan(((143+y)*N+171)*3,203*3)))
                    throw new Exception("RGB16 crop mismatch.");
            for (int y=0;y<N;y++)
                if (!filtered.AsSpan(y*N*3,32*3).SequenceEqual(high.AsSpan(y*N*3,32*3)))
                    throw new Exception("RGB16 stationary exterior changed.");
            byte[] Render(Mapping map,byte[] input,bool aa) =>
                FinalRenderer.Render(map,input,method:method,antiAlias:aa);
            if (!Render(mild,stripes,true).SequenceEqual(Render(mild,stripes,false)))
                throw new Exception("Mild deformation changed.");
            if (!Render(extreme,flat,true).SequenceEqual(flat)) throw new Exception("Constant image changed.");
            foreach (var (name,map,input) in new[]{("stripes",narrow,stripes),("diagonal",diagonal,stripes),
                ("photo",both,photo)})
            {
                var raw=Render(map,input,false);
                var timer=Stopwatch.StartNew();
                var result=Render(map,input,true);
                timer.Stop();
                Console.WriteLine($"{method} {name} {timer.Elapsed.TotalMilliseconds:F2} ms, peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
                File.WriteAllBytes(PathFor($"{name}-{method}-off"),raw);
                File.WriteAllBytes(PathFor($"{name}-{method}-on"),result);
                var region=FinalRenderer.RenderRegion(map,input,171,143,203,211,workers:1,method:method);
                for (int y=0;y<211;y++)
                    if (!region.AsSpan(y*203*3,203*3).SequenceEqual(result.AsSpan(((143+y)*N+171)*3,203*3)))
                        throw new Exception("Tile or crop mismatch.");
                for (int y=0;y<N;y++)
                    if (!result.AsSpan(y*N*3,32*3).SequenceEqual(input.AsSpan(y*N*3,32*3)))
                        throw new Exception("Uncompressed exterior changed.");
            }
        }
    }
}
