using System.Diagnostics;
using System.Text.Json;
using CurveWarp.Deformation;
using CurveWarp.Geometry;
using CurveWarp.Imaging;
using static Scenarios;

static class BezierTrial
{
    static void Require(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
    }

    static void Reject<T>(Action test) where T:Exception
    {
        try { test(); }
        catch (T) { return; }
        throw new Exception("Expected "+typeof(T).Name);
    }

    internal static double Error(BezierSession session, int id, int segments)
    {
        double peak = 0;
        for (int j = 0; j < segments; j++)
        for (int i = 0; i <= 1009; i++)
        {
            double t = i/1009.0;
            Point p = session.SourceAt(id,j,t);
            Point q = session.TargetAt(id,j,t);
            peak = Math.Max(peak,(session.Current.Forward(p)-q).Length);
        }
        return peak;
    }

    static Cubic Shift(double y) => new(default,new(0,y),new(0,y),default);

    public static void Tests()
    {
        Cubic trace = new(new(8,42),new(65,16),new(122,72),new(184,42));
        var (left,right) = trace.Split(.37);
        for (int i = 0; i <= 100; i++)
        {
            double t = i/100.0;
            Point p = t < .37 ? left.At(t/.37) : right.At((t-.37)/.63);
            Require((p-trace.At(t)).Length < 1e-10,"de Casteljau");
        }
        Cubic guard = new(new(0,91),new(60,107),new(128,77),new(192,91));
        var s = new BezierSession(192,160,8,[[guard]]);
        Cubic[] source = [trace];
        int first = s.Bind(source);
        source[0] = default;
        Require(s.Current.Identity && s.SourceAt(first,0,.5)==trace.At(.5),"Initial bind");
        var line = Cubic.Line(trace.A,trace.D);
        var map = s.SetTarget(first,[line]);
        Require(Error(s,first,1)<=s.ErrorBound && Error(s,0,1)<=s.ProtectionBound,"Curve bounds");
        Console.WriteLine($"S-curve {Error(s,first,1):G5} protected {Error(s,0,1):G5} bounds {s.ErrorBound:G4} {s.ProtectionBound:G4}");
        var strict = new BezierSession(192,160,8,[[guard]],.01,.00025);
        var tighter = strict.Bind([trace]);
        strict.SetTarget(tighter,[line]);
        Require(Error(strict,tighter,1) < Error(s,first,1) &&
            Error(strict,0,1) <= strict.ProtectionBound && strict.ProtectionBound <= .00025,
            "Tightened chord tolerance");
        Console.WriteLine($"Tight S-curve {Error(strict,tighter,1):G5} protected {Error(strict,0,1):G5} bounds {strict.ErrorBound:G4} {strict.ProtectionBound:G4}, knots {s.KnotCount} to {strict.KnotCount}");
        byte[] rgb = new byte[192*160*3];
        new Random(11).NextBytes(rgb);
        byte[] before = Renderer.Render(map,rgb);
        Cubic second = new(new(16,125),new(60,117),new(120,136),new(176,125));
        int id = s.Bind([second]);
        Require(ReferenceEquals(map,s.Current) && Error(s,id,1)<1e-9,"Preview bind");
        Require(Renderer.Render(s.Current,rgb).SequenceEqual(before),"Binding bytes");
        var small = s.SetOffset(id,[Shift(.0001)]);
        double motion = 0;
        for (double y = .5; y < 160; y++)
        for (double x = .5; x < 192; x++)
        {
            var p = new Point(x,y);
            motion = Math.Max(motion,(map.Forward(p)-small.Forward(p)).Length);
        }
        Require(motion is > 0 and < .0002,"First edit continuity");
        var changed = s.SetOffset(id,[Shift(3)]);
        var result = Renderer.Render(changed,rgb);
        Require(!result.SequenceEqual(before),"Additional edit");
        Require(Error(s,first,1)<=s.ErrorBound && Error(s,id,1)<=s.ErrorBound &&
            Error(s,0,1)<=s.ProtectionBound,"Existing constraints");
        for (int y = 0; y <= 160; y += 4)
        for (int x = 0; x <= 192; x += 4)
        {
            var p = new Point(x,y);
            Require((changed.Inverse(changed.Forward(p))-p).Length < 1e-8,"Inverse");
        }
        Require(ReferenceEquals(s.SetOffset(id,[default]),map),"Exact return to bound state");
        Require(Renderer.Render(s.SetOffset(id,[Shift(3)]),rgb).SequenceEqual(result),"Repeat");
        var prior = s.Current;
        Reject<ArgumentException>(() => s.SetTarget(id,[second with { B = new(double.NaN,0) }]));
        Reject<ArgumentException>(() => s.Bind([second,trace]));
        Reject<ArgumentException>(() => s.SetTarget(0,[guard]));
        Reject<OperationCanceledException>(() => s.SetOffset(id,[Shift(1)],new(true)));
        Reject<ArgumentException>(() => s.Bind([second with { A = new(-2,30) }]));
        Reject<ArithmeticException>(() => s.SetOffset(id,[Shift(-110)]));
        Require(ReferenceEquals(prior,s.Current) && Error(s,id,1)<.05,"Rejected edits");
        int original = s.Bind([Cubic.Line(new(24,68),new(160,68))],onPreview:false);
        Require(ReferenceEquals(prior,s.Current) && Error(s,original,1)<1e-9,"Original bind");
        var third = s.SetOffset(original,[Shift(.3)]);
        Require(Error(s,original,1)<=s.ErrorBound && Error(s,0,1)<=s.ProtectionBound,"Third stage");
        Renderer.Render(third,rgb);
        var newFirst = s.SetTarget(first,[line+Shift(.5)]);
        Require(Error(s,first,1)<=s.ErrorBound && Error(s,id,1)<=s.ErrorBound &&
            Error(s,original,1)<=s.ErrorBound && Error(s,0,1)<=s.ProtectionBound,"Edit older target");
        Require(Renderer.Render(newFirst,rgb).Length==rgb.Length,"Three-stage render");
        Require(Renderer.Render(s.SetTarget(first,[line]),rgb).SequenceEqual(Renderer.Render(third,rgb)),
            "Return after older target edit");
        Console.WriteLine($"First edit max motion {motion:G5}, third stage error {Error(s,original,1):G5}");

        var crossed = new BezierSession(128,128,8);
        int h = crossed.Bind([Cubic.Line(new(16,60),new(112,60))]);
        var horizontal = crossed.SetTarget(h,[Cubic.Line(new(16,64),new(112,64))]);
        int v = crossed.Bind([Cubic.Line(new(64,16),new(64,112))]);
        Reject<ArgumentException>(() => crossed.SetOffset(v,[Shift(2)]));
        Require(ReferenceEquals(crossed.Current,horizontal),"Crossing conflict");
        crossed.SetTarget(v,[Cubic.Line(new(64,17),new(64,111))]);
        Require(Error(crossed,h,1)<1e-7 && Error(crossed,v,1)<1e-7,"Compatible crossing");

        Mapping Paired(bool reverse)
        {
            var pair = new BezierSession(192,160,8);
            int a = pair.Bind([trace]);
            int b = pair.Bind([second]);
            if (reverse) pair.SetOffset(b,[Shift(3)]);
            pair.SetTarget(a,[line]);
            if (!reverse) pair.SetOffset(b,[Shift(3)]);
            return pair.Current;
        }
        Require(Renderer.Render(Paired(false),rgb).SequenceEqual(Renderer.Render(Paired(true),rgb)),
            "Edit order within a single binding state");
        Mapping Staged(bool reverse)
        {
            var pair = new BezierSession(192,160,8,[[guard]]);
            Cubic lower = second + new Cubic(default,new(2,3),new(-1,2),default);
            void Apply(Cubic c, Cubic target) => pair.SetTarget(pair.Bind([c],onPreview:false),[target]);
            if (reverse) Apply(second,lower);
            Apply(trace,line);
            if (!reverse) Apply(second,lower);
            Require(Error(pair,0,1)<=pair.ProtectionBound,"Staged curved protection");
            return pair.Current;
        }
        Require(Staged(false).Triangles().SequenceEqual(Staged(true).Triangles()),
            "Reversed binding changed the two-dimensional field");
        RefinementTests();
    }

    private static void RefinementTests()
    {
        Cubic guard = new(new(0,128),new(80,134),new(160,122),new(256,128));
        Cubic[] paths = [Cubic.Line(new(0,56),new(256,56)),
            Cubic.Line(new(0,96),new(256,96)), Cubic.Line(new(0,192),new(256,192))];
        Mapping Solve(bool reverse, ShapePrior? prior = null)
        {
            var guides = reverse ? paths.Reverse().ToArray() : paths.ToArray();
            var s = new BezierSession(256,256,4,[[guard]],correctedMetric:prior==null,
                refinementGuides:guides,prior:prior);
            Array.Clear(guides);
            foreach (int i in reverse ? new[]{2,1,0} : new[]{0,1,2})
            {
                var before = s.Current;
                int id = s.Bind([paths[i]],onPreview:false);
                Require(ReferenceEquals(before,s.Current),"Refined bind");
                if (id==1) Require(s.SetTarget(id,[paths[i]]).Identity,"Nonzero motion at rest");
                s.SetTarget(id,[paths[i]+Shift(i-1.25)]);
                Require(Error(s,0,1)<=s.ProtectionBound && s.ProtectionBound<=.002 &&
                    Error(s,id,1)<=s.ErrorBound,"Curved protection on local mesh");
            }
            var result = s.Current;
            Cubic trace = Cubic.Line(new(16,160),new(240,160));
            int preview = s.Bind([trace]);
            Require(ReferenceEquals(result,s.Current),"Refined preview bind");
            var tiny = s.SetOffset(preview,[Shift(.0001)]);
            Require(tiny.Triangles().All(t =>
                (result.Forward(t.Source.A)-t.Destination.A).Length < .0002),"Preview jump");
            Require(ReferenceEquals(result,s.SetOffset(preview,[default])),"Refined restore");
            Reject<ArithmeticException>(() => s.SetOffset(preview,[Shift(200)]));
            Require(ReferenceEquals(result,s.Current),"Rejected metric edit published");
            return result;
        }
        Require(Solve(false).Triangles().SequenceEqual(Solve(true).Triangles()),"Refined history");
        var rgb = new byte[256*256*3];
        Require(ShapePrior.HorizontalEdges(256,256,rgb).TrackCount==0,"Flat image fallback");
        for (int y = 0; y < 256; y++)
        for (int x = 0; x < 256; x++)
        {
            double wave = Math.Sin((y+3*Math.Sin(Math.PI*x/256))*Math.PI/16);
            rgb.AsSpan((y*256+x)*3,3).Fill((byte)(120+90*wave));
        }
        var tracks = ShapePrior.HorizontalEdges(256,256,rgb);
        Require(tracks.TrackCount>=3,"Track detection");
        var contrast = ShapePrior.Contrast(256,256,rgb);
        Reject<ArgumentException>(() => new BezierSession(128,128,4,prior:tracks));
        Reject<ArgumentException>(() => new BezierSession(256,256,4,correctedMetric:true,prior:contrast));
        Reject<ArgumentException>(() => ShapePrior.Contrast(256,256,rgb.AsSpan(1)));
        var tracked = Solve(false,tracks);
        var weighted = Solve(false,contrast);
        Array.Clear(rgb);
        Require(tracked.Triangles().SequenceEqual(Solve(true,tracks).Triangles()),"Track history");
        Require(weighted.Triangles().SequenceEqual(Solve(true,contrast).Triangles()),"Contrast history");
        foreach (var prior in new[] {ShapePrior.Membrane,ShapePrior.Screened})
            Require(Solve(false,prior).Triangles().SequenceEqual(Solve(true,prior).Triangles()),"Prior history");

        // At the midpoint of a 4 px edge, this quadratic arch differs
        // from linear interpolation by 3*20*(4/64)^2/4 = 0.05859375 px.
        var shortLine = Cubic.Line(new(96,64),new(160,64));
        var arch = shortLine+Shift(20);
        var coarse = new BezierSession(256,256,4);
        int id = coarse.Bind([shortLine]);
        Reject<ArithmeticException>(() => coarse.SetTarget(id,[arch]));
        Require(coarse.Current.Identity,"Failed coarse edit published");
        var refined = new BezierSession(256,256,4,refinementGuides:[shortLine]);
        id = refined.Bind([shortLine]);
        refined.SetTarget(id,[arch]);
        Require(Error(refined,id,1)<.015 && refined.ErrorBound<=.05,"Local arch accuracy");
    }

    // Cubic Hermite approximation of the same two sine traces as PoC B.
    internal static Cubic[] Bow(double line, double strength, int n = 8)
    {
        int dx = Size/n;
        double amp = Math.Sin(Math.PI*line/2)*12*strength;
        Point P(int x) => new(x,128*line + (x==Size ? 0 : amp*Math.Sin(Math.PI*x/Size)));
        Point H(int x) => new(dx/3.0,dx/3.0 * amp*Math.PI/Size*Math.Cos(Math.PI*x/Size));
        return Enumerable.Range(0,n).Select(j => {
            int a = dx*j, b = a+dx;
            return new Cubic(P(a),P(a)+H(a),P(b)-H(b),P(b));
        }).ToArray();
    }

    // Simulate a preview trace by fitting through four points on the
    // visible feature. Mapping just the original handles is not equivalent.
    internal static Cubic PreviewTrace(Mapping map, Cubic original)
    {
        var a = map.Forward(original.A);
        var d = map.Forward(original.D);
        var u = map.Forward(original.At(1.0/3))*27 - a*8 - d;
        var v = map.Forward(original.At(2.0/3))*27 - a - d*8;
        return new(a,(u*2-v)*(1.0/18),(v*2-u)*(1.0/18),d);
    }

    public static void Run(string mode,string folder)
    {
        var rgb = Pattern();
        var session = new BezierSession(Size,Size,Step,[[Cubic.Line(new(0,256),new(512,256))]]);
        int first = session.Bind(Bow(1,1));
        int second = mode == "joint" ? session.Bind(Bow(3,1)) : -1;
        var initial = session.SetTarget(first,Bow(1,0));
        var before = Renderer.Render(initial,rgb);
        int n = mode == "preview" ? 32 : 8;
        var lower = Bow(3,1,n);
        var trace = mode == "preview" ? lower.Select(c => PreviewTrace(initial,c)).ToArray() : lower;
        var timer = new Stopwatch();
        if (second == -1)
        {
            timer.Start();
            second = session.Bind(trace,onPreview:mode=="preview");
            timer.Stop();
        }
        double bind = timer.Elapsed.TotalMilliseconds;
        Require(ReferenceEquals(initial,session.Current) &&
            Renderer.Render(session.Current,rgb).SequenceEqual(before),"Unchanged bind");
        double bindError = mode == "joint" ? 0 : Error(session,second,n);
        Require(bindError<1e-8,"Bind correspondence");
        double tracing = 0;
        for (int j = 0; j < n; j++)
        for (int i = 0; i <= 101; i++)
        {
            double t = i/101.0;
            tracing = Math.Max(tracing,(session.SourceAt(second,j,t)-lower[j].At(t)).Length);
        }
        Require(tracing<.05,"Preview trace mismatch");
        var acceptedAtBind = session.Current;
        timer.Restart();
        var corrected = session.SetTarget(second,Bow(3,0,n));
        double prepare = timer.Elapsed.TotalMilliseconds;
        var firstResult = Renderer.Render(corrected,rgb);
        int builds = session.Preparations;
        var times = new double[30];
        var renders = new double[30];
        for (int i = 0; i < times.Length; i++)
        {
            var target = Bow(3, .25*(29-i)/29,n);
            timer.Restart();
            corrected = session.SetTarget(second,target);
            times[i] = timer.Elapsed.TotalMilliseconds;
            timer.Restart();
            Renderer.Render(corrected,rgb);
            renders[i] = timer.Elapsed.TotalMilliseconds;
        }
        Array.Sort(times);
        Array.Sort(renders);
        Require(Renderer.Render(corrected,rgb).SequenceEqual(firstResult),"Repeated photo edit");
        double peak = Process.GetCurrentProcess().PeakWorkingSet64/1048576.0;
        double max = Math.Max(Error(session,first,8),Error(session,second,n));
        double protection = Error(session,0,1);
        Require(max <= session.ErrorBound && protection <= session.ProtectionBound,"Final bounds");
        double field = 0, worst = 0, inverse = 0;
        using var coordinates = new BinaryWriter(File.Open(Path.Combine(folder,mode+".xy"),FileMode.CreateNew));
        for (double y = .5; y < Size; y++)
        for (double x = .5; x < Size; x++)
        {
            var src = new Point(x,y+12*Math.Sin(Math.PI*x/Size)*Math.Sin(2*Math.PI*y/Size));
            var dst = corrected.Forward(src);
            double error = (dst-new Point(x,y)).Length;
            field += error;
            worst = Math.Max(worst,error);
            inverse = Math.Max(inverse,(corrected.Inverse(dst)-src).Length);
            Point q = corrected.Inverse(new(x,y));
            coordinates.Write(q.X);
            coordinates.Write(q.Y);
        }
        Require(inverse < 1e-7,"Round trip");
        foreach (string path in Directory.GetFiles(folder,"*.input"))
        {
            byte[] photo = File.ReadAllBytes(path);
            Require(Renderer.Render(initial,photo).SequenceEqual(Renderer.Render(acceptedAtBind,photo)),
                "Photo changed on bind");
            using var file = File.Open(path+"."+mode,FileMode.CreateNew);
            file.Write(Renderer.Render(corrected,photo));
        }
        Console.WriteLine(JsonSerializer.Serialize(new { mode,bind,bindError,tracing,prepare,
            rebuilds=session.Preparations-builds,session.KnotCount,update=(times[14]+times[15])*.5,
            p95=.45*times[27]+.55*times[28],render=(renders[14]+renders[15])*.5,peak,
            max,protection,session.ErrorBound,session.ProtectionBound,
            fieldMean=field/(Size*Size),worst,inverse }));
    }
}
