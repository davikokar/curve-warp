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
