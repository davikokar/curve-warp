using CurveWarp.Deformation;
using CurveWarp.Geometry;
using CurveWarp.Imaging;
using System.Diagnostics;
using System.Text.Json;
using static Scenarios;
using static BezierTrial;

static class ShapeTrial
{
    public static void Run(string fixture, string mode, string folder, string? image = null)
    {
        string prefix = Path.Combine(folder,fixture+"-"+mode);
        ShapePrior? prior = null;
        double cue = 0;
        if (image != null)
        {
            var bytes = image=="all" ? null : File.ReadAllBytes(Path.Combine(folder,fixture+"-"+image+".input"));
            var timer = Stopwatch.StartNew();
            prior = mode switch
            {
                "base" => null,
                "membrane" => ShapePrior.Membrane,
                "screened" => ShapePrior.Screened,
                "contrast" => ShapePrior.Contrast(Size,Size,bytes),
                "edges" => ShapePrior.HorizontalEdges(Size,Size,bytes),
                _ => throw new ArgumentException("Unknown prior")
            };
            cue = timer.Elapsed.TotalMilliseconds;
            prefix += "-"+image;
        }
        bool metric = mode.StartsWith("corrected");
        int step = mode.EndsWith("4") ? 4 : 8;
        Cubic[] Trace(int i, double strength)
        {
            int level = 1+2*i;
            var bow = Bow(level,strength);
            if (fixture=="bows") return bow;
            Point Transform(Point p) => new(p.X+.45*(p.Y-level*128),p.Y);
            return bow.Select(c => new Cubic(Transform(c.A),Transform(c.B),
                Transform(c.C),Transform(c.D))).ToArray();
        }
        var guides = Trace(0,1).Concat(Trace(1,1)).ToArray();
        BezierSession Create(bool reverse) => new(Size,Size,step,[[Cubic.Line(new(0,256),new(512,256))]],
            correctedMetric:metric,refinementGuides:mode.EndsWith("Local") ?
                (reverse ? guides.Reverse().ToArray() : guides) : null,prior:prior);
        var grid = Pattern();
        double movement = 0, guard = 0, residual = 0;
        var watch = new Stopwatch();
        double first = 0, second = 0;
        int last = -1;
        BezierSession Staged(bool reverse)
        {
            var session = Create(reverse);
            foreach (int i in reverse ? new[]{1,0} : new[]{0,1})
            {
                var before = session.Current;
                int id = session.Bind(Trace(i,1),onPreview:false);
                if (!ReferenceEquals(before,session.Current) ||
                    !Renderer.Render(before,grid).SequenceEqual(Renderer.Render(session.Current,grid)))
                    throw new Exception("Bind changed pixels");
                if (id==2)
                {
                    var delta = Bow(1,.0001/12).Zip(Bow(1,0),(a,b) => a-b).ToArray();
                    var tiny = session.SetOffset(id,delta);
                    foreach (var (a,b) in tiny.Triangles())
                    {
                        movement = Math.Max(movement,(before.Forward(a.A)-b.A).Length);
                        movement = Math.Max(movement,(before.Forward(a.B)-b.B).Length);
                        movement = Math.Max(movement,(before.Forward(a.C)-b.C).Length);
                    }
                    if (!(movement > 0 && movement < .0002)) throw new Exception($"Jump {movement}");
                    if (!ReferenceEquals(before,session.SetOffset(id,new Cubic[8])))
                        throw new Exception("Restore failed");
                }
                var target = Trace(i,0);
                watch.Restart();
                session.SetTarget(id,target);
                if (!reverse)
                {
                    if (id==1) first = watch.Elapsed.TotalMilliseconds;
                    else second = watch.Elapsed.TotalMilliseconds;
                    last = id;
                }
                for (int j = 1; j <= id; j++)
                    residual = Math.Max(residual,Error(session,j,8));
                guard = Math.Max(guard,Error(session,0,1));
            }
            return session;
        }
        var s = Staged(false);
        var expected = s.Current;
        if (!expected.Triangles().SequenceEqual(Staged(true).Current.Triangles()))
            throw new Exception("History dependence");
        var joint = Create(false);
        int a = joint.Bind(Trace(0,1)), b = joint.Bind(Trace(1,1));
        joint.SetTarget(a,Trace(0,0));
        if (!expected.Triangles().SequenceEqual(joint.SetTarget(b,Trace(1,0)).Triangles()))
            throw new Exception("Joint solve mismatch");
        var update = new List<double>();
        var render = new List<double>();
        for (int i = 19; i >= 0; i--)
        {
            var target = Trace(1,i*.01);
            watch.Restart();
            var map = s.SetTarget(last,target);
            update.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            Renderer.Render(map,grid);
            render.Add(watch.Elapsed.TotalMilliseconds);
        }
        if (s.Preparations!=2 || !expected.Triangles().SequenceEqual(s.Current.Triangles())
            || guard > 1e-8 || residual > .05) throw new Exception("Invalid repeated edit");
        update.Sort();
        render.Sort();
        double peak = Process.GetCurrentProcess().PeakWorkingSet64/1048576.0;
        using var xy = new BinaryWriter(File.Open(prefix+".xy",FileMode.CreateNew));
        if (image == null || fixture=="bows" && image is "all" or "smooth-wall")
        {
            using var file = new BinaryWriter(File.Open(prefix+".mesh",FileMode.CreateNew));
            foreach (var (src,dst) in s.Current.Triangles())
            foreach (var p in new[] {src.A,src.B,src.C,dst.A,dst.B,dst.C})
            {
                file.Write(p.X);
                file.Write(p.Y);
            }
        }
        for (double y = .5; y < Size; y++)
        for (double x = .5; x < Size; x++)
        {
            var q = s.Current.Inverse(new(x,y));
            xy.Write(q.X);
            xy.Write(q.Y);
        }
        foreach (var path in Directory.GetFiles(folder,fixture+"-*.input"))
        {
            if (image != null && image!="all" && Path.GetFileName(path)!=fixture+"-"+image+".input") continue;
            File.WriteAllBytes(prefix+"-"+Path.GetFileNameWithoutExtension(path),
                Renderer.Render(s.Current,File.ReadAllBytes(path)));
        }
        Console.WriteLine(JsonSerializer.Serialize(new {fixture,mode,first,second,s.VertexCount,
            s.Iterations,s.KnotCount,guard,residual,movement,s.Current.MinimumAreaRatio,cue,
            tracks=prior?.TrackCount ?? 0, observations=prior?.Observations,
            update=(update[9]+update[10])/2,p95=.95*update[18]+.05*update[19],
            render=(render[9]+render[10])/2,peak}));
    }
}

