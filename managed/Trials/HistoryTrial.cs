using CurveWarp.Deformation;
using CurveWarp.Geometry;
using CurveWarp.Imaging;
using System.Diagnostics;
using System.Text.Json;
using static Scenarios;
using static BezierTrial;

static class HistoryTrial
{
    // Each configuration runs in a fresh process. Use exactly the same original
    // traces and absolute targets for equivalence, plus a separate retracing case.
    public static void Run(string mode,string folder)
    {
        double[] levels = [1,3,.5,1.5,2.5,3.5];
        int[] order = mode switch
        {
            "joint" or "forward" or "preview" => [0,1,2,3,4,5],
            "reverse" => [5,4,3,2,1,0],
            "interleaved" => [4,1,3,0,5,2],
            _ => throw new ArgumentException("Unknown history")
        };
        var s = new BezierSession(Size,Size,Step,[[Cubic.Line(new(0,256),new(512,256))]]);
        int n = mode=="preview" ? 32 : 8;
        var ids = new int[levels.Length];
        var photos = Directory.GetFiles(folder,"*.input").Select(p => (p,File.ReadAllBytes(p))).ToArray();
        var stages = new List<object>();
        double tracing = 0, worstTiny = 0, bindMax = 0, protection = 0, error = 0;
        var watch = new Stopwatch();
        void BindCurve(int index)
        {
            var before = s.Current;
            var source = Bow(levels[index],1,n);
            var trace = mode=="preview" && !before.Identity ?
                source.Select(c => PreviewTrace(before,c)).ToArray() : source;
            watch.Restart();
            int id = ids[index] = s.Bind(trace,onPreview:mode=="preview");
            bindMax = Math.Max(bindMax,watch.Elapsed.TotalMilliseconds);
            if (!ReferenceEquals(before,s.Current) || Error(s,id,n)>1e-7)
                throw new Exception("Bind changed geometry");
            foreach (var (_,rgb) in photos)
                if (!Renderer.Render(before,rgb).SequenceEqual(Renderer.Render(s.Current,rgb)))
                    throw new Exception("Bind changed pixels");
            for (int j = 0; j < n; j++)
            for (int k = 0; k <= 101; k++)
            {
                double t = k/101.0;
                tracing = Math.Max(tracing,(s.SourceAt(id,j,t)-source[j].At(t)).Length);
            }
        }
        if (mode=="joint")
            foreach (int i in order) BindCurve(i);
        var grid = Pattern();
        foreach (int index in order)
        {
            if (mode!="joint") BindCurve(index);
            int id = ids[index];
            var before = s.Current;
            watch.Restart();
            // Exactly zero at both fixed endpoints.
            var tiny = s.SetOffset(id,Bow(levels[index],.0001/12,n)
                .Zip(Bow(levels[index],0,n),(a,b) => a-b).ToArray());
            double first = watch.Elapsed.TotalMilliseconds;
            double movement = 0;
            for (double y = .5; y < Size; y++)
            for (double x = .5; x < Size; x++)
            {
                Point p = new(x,y);
                movement = Math.Max(movement,(tiny.Forward(p)-before.Forward(p)).Length);
            }
            if (!(movement > 0 && movement < .0002)) throw new Exception($"First edit jump {movement}");
            worstTiny = Math.Max(worstTiny,movement);
            if (mode != "joint" && !ReferenceEquals(before,s.SetOffset(id,new Cubic[n])))
                throw new Exception("Restoring the bind state failed");
            int builds = s.Preparations;
            var final = s.SetTarget(id,Bow(levels[index],0,n));
            var expected = Renderer.Render(final,grid);
            var times = new List<double>();
            var renders = new List<double>();
            for (int frame = 0; frame < 30; frame++)
            {
                var target = Bow(levels[index],.2*(29-frame)/29,n);
                watch.Restart();
                var edit = s.SetTarget(id,target);
                times.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart();
                var rgb = Renderer.Render(edit,grid);
                renders.Add(watch.Elapsed.TotalMilliseconds);
                if (frame==29 && !expected.SequenceEqual(rgb)) throw new Exception("Edit drift");
            }
            if (s.Preparations != builds) throw new Exception("Target-only rebuild");
            foreach (int active in ids.Where(i => i>0)) error = Math.Max(error,Error(s,active,n));
            protection = Math.Max(protection,Error(s,0,1));
            if (error > .05 || protection > .002) throw new Exception("Constraint budget exceeded");
            times.Sort();
            renders.Sort();
            stages.Add(new {index,first,movement,update=(times[14]+times[15])/2,
                p95=.45*times[27]+.55*times[28], render=(renders[14]+renders[15])/2,
                peak=Process.GetCurrentProcess().PeakWorkingSet64/1048576.0});
        }
        foreach (var (path,rgb) in photos)
        {
            using var file = File.Open(path+"."+mode,FileMode.CreateNew);
            file.Write(Renderer.Render(s.Current,rgb));
        }
        string prefix = Path.Combine(folder,mode);
        if (mode=="joint")
        {
            using var file = new BinaryWriter(File.Open(prefix+".mesh",FileMode.CreateNew));
            foreach (var (a,b) in s.Current.Triangles())
            foreach (var p in new[] {a.A,a.B,a.C,b.A,b.B,b.C})
            {
                file.Write(p.X);
                file.Write(p.Y);
            }
        }
        using var xy = new BinaryWriter(File.Open(prefix+".xy",FileMode.CreateNew));
        using var field = new BinaryWriter(File.Open(prefix+".forward",FileMode.CreateNew));
        double worst = 0, sum = 0;
        for (double y = .5; y < Size; y++)
        for (double x = .5; x < Size; x++)
        {
            var p = new Point(x,y);
            var q = s.Current.Inverse(p);
            xy.Write(q.X);
            xy.Write(q.Y);
            var f = s.Current.Forward(p);
            field.Write(f.X);
            field.Write(f.Y);
            double dy = 12*Math.Sin(Math.PI*x/Size)*Math.Sin(2*Math.PI*y/Size);
            double diff = (s.Current.Forward(new Point(x,y+dy))-p).Length;
            worst = Math.Max(worst,diff);
            sum += diff;
        }
        Console.WriteLine(JsonSerializer.Serialize(new {mode,stages,tracing,worstTiny,bindMax,
            error,protection,s.Preparations,worst,mean=sum/(Size*Size),s.Current.MinimumAreaRatio}));
    }
}
