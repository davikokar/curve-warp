using CurveWarp.Geometry;
using CurveWarp.Deformation;
using CurveWarp.Imaging;
using System.Diagnostics;
using System.Text.Json;
using static Scenarios;

static class Comparison
{
    private static Point Rotate(Point p)
    {
        const double angle = Math.PI / 20;
        var a = p - new Point(256,256);
        return new Point(256,256) + new Point(Math.Cos(angle)*a.X - Math.Sin(angle)*a.Y,
            Math.Sin(angle)*a.X + Math.Cos(angle)*a.Y);
    }

    private static (Point[], Point[]) Square()
    {
        Point[] corners = [new(176,176), new(336,176), new(336,336), new(176,336)];
        return (corners, corners.Select(Rotate).ToArray());
    }

    private static byte[] SquarePattern()
    {
        var pixels = new byte[Size*Size*3];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            int i = 3*(Size*y+x);
            double r = Math.Max(Math.Abs(x+.5-256),Math.Abs(y+.5-256));
            bool line = x%16 == 0 || y%16 == 0;
            (int red,int green,int blue) = Math.Abs(r-80) < 2 ? (254,185,66)
                : r < 80 ? (line ? (169,230,241) : (17,95,124))
                : (line ? (59,74,91) : (27,37,52));
            pixels[i] = (byte)red;
            pixels[i+1] = (byte)green;
            pixels[i+2] = (byte)blue;
        }
        return pixels;
    }

    private static void CheckMls(int alpha)
    {
        var (p, q) = Square();
        var d = q.Zip(p, (a,b) => a-b).ToArray();
        foreach (var x in p.Append(new Point(227.5, 290.25)))
            if ((RigidMls.Evaluate(x,p,d,alpha)-Rotate(x)).Length > 1e-10)
                throw new Exception("Failed exact rigid rotation");
        var shift = new Point(3.5,-7);
        var probe = new Point(236, 273);
        if ((RigidMls.Evaluate(probe,p,p.Select(_ => shift).ToArray(),alpha)-probe-shift).Length > 1e-10)
            throw new Exception("Failed exact translation");
        var warp = new RigidMls(32,32,8,[new(8,8),new(8,8),new(0,4)],8,alpha);
        void Reject<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception("Expected " + typeof(T).Name);
        }
        Reject<ArgumentException>(() => warp.Trial([new(8,8),new(9,8),new(0,4)]));
        Reject<ArgumentException>(() => warp.Trial([new(8,8),new(8,8),new(0,5)]));
        Reject<ArgumentException>(() => warp.Trial([new(double.NaN,8),new(8,8),new(0,4)]));
        Reject<ArithmeticException>(() => warp.Trial([new(-8,8),new(-8,8),new(0,4)]));
        Reject<OperationCanceledException>(() => warp.Trial([],new(true)));
        Reject<ArithmeticException>(() => RigidMls.Evaluate(new(256,256),p,
            p.Select(a => new Point(256,256)-a).ToArray(),alpha));
    }

    public static void Run(string method, string fixture, string directory, int borderStep = Step)
    {
        var (source, target) = fixture switch
        {
            "horizon" => (Trace(1), Target(1)),
            "mixed" or "offset" or "strip" => Mixed(),
            "bows" or "fine" => Bows(false),
            "dense" => Bows(true),
            "square" => Square(),
            _ => throw new ArgumentException("Unknown fixture")
        };
        // Shift only the protected line halfway between mesh rows.
        int protectedY = fixture is "offset" or "strip" ? 252 : 256;
        if (fixture == "offset")
            for (int i = 0; i < source.Length; i++)
                if (source[i].Y == 256) source[i] = target[i] = new(source[i].X, protectedY);
        if (fixture == "strip")
        {
            // Explicit diagnostic alternative. Freezing both rows protects an
            // entire 8 px band, which changes the requested extent.
            var upper = Trace(2).Select(p => new Point(p.X,248)).ToArray();
            source = [..source, ..upper];
            target = [..target, ..upper];
        }
        int step = fixture == "fine" ? Step/2 : Step;
        int alpha = method switch { "biharmonic" => 0, "mls1" => 1, "mls2" => 2,
            _ => throw new ArgumentException("Unknown solver") };
        Func<Point[],Mapping> Prepare(Point[] samples)
        {
            if (alpha == 0)
            {
                var warp = new PreparedWarp(Size,Size,step,samples);
                return t => warp.Solve(t);
            }
            var mls = new RigidMls(Size,Size,step,samples,borderStep,alpha);
            return t => mls.Trial(t);
        }
        var clock = Stopwatch.StartNew();
        var solve = Prepare(source);
        double prepare = clock.Elapsed.TotalMilliseconds;
        byte[] rgb = fixture == "square" ? SquarePattern() : Pattern();
        var map = solve(target);
        byte[] first = Renderer.Render(map,rgb);
        var times = new List<double>();
        var renders = new List<double>();
        for (int frame = 1; frame <= 30; frame++)
        {
            var t = source.Select((p,i) => p+(target[i]-p)*(frame/30.0)).ToArray();
            clock.Restart();
            var update = solve(t);
            times.Add(clock.Elapsed.TotalMilliseconds);
            clock.Restart();
            Renderer.Render(update,rgb);
            renders.Add(clock.Elapsed.TotalMilliseconds);
        }
        double peak = Process.GetCurrentProcess().PeakWorkingSet64/1048576.0;
        times.Sort();
        renders.Sort();
        static double Median(List<double> t) => (t[14]+t[15])/2;
        static double P95(List<double> t) => t[27]*.45+t[28]*.55;
        if (!solve(source).Identity || !Renderer.Render(solve(target),rgb).SequenceEqual(first))
            throw new Exception("Identity or repeated edit failed");
        if (alpha != 0 && fixture == "bows" && borderStep == Step)
        {
            CheckMls(alpha);
            var offsets = target.Zip(source, (q,p) => q-p).ToArray();
            for (int i = 0; i < source.Length; i++)
                if ((RigidMls.Evaluate(source[i],source,offsets,alpha)-target[i]).Length > 1e-10)
                    throw new Exception("Continuous MLS pin failed");
            var reversed = Prepare(source.Reverse().ToArray())(target.Reverse().ToArray());
            if (!Renderer.Render(reversed,rgb).SequenceEqual(first)) throw new Exception("Order");
        }
        var hard = source.Select((p,i) => (map.Forward(p)-target[i]).Length).ToArray();
        double protection = 0;
        if (fixture is "mixed" or "offset" or "strip" or "bows" or "fine" or "dense")
        {
            // Include every vertical edge and diagonal crossing. The norm of
            // affine displacement along each remaining segment is convex.
            for (double x = 0; x <= Size; x += .5)
                protection = Math.Max(protection,(map.Forward(new(x,protectedY))-new Point(x,protectedY)).Length);
        }
        if (!(protection <= 1e-7) && fixture != "offset")
            throw new Exception("Protection moved");
        var errors = new List<double>();
        if (fixture != "square")
        {
            for (double x = .25; x < Size; x += .5)
            {
                errors.Add((map.Forward(Source(x,1))-new Point(x,128)).Length);
                if (fixture is "bows" or "fine" or "dense")
                    errors.Add((map.Forward(Source(x,3))-new Point(x,384)).Length);
            }
            if (fixture is "mixed" or "offset" or "strip")
                for (double y = 304.25; y < 448; y += .5)
                    errors.Add((map.Forward(Edge(y))-new Point(340,y)).Length);
        }
        else
        {
            for (int i = 0; i < 4; i++)
            for (double t = .25; t < 160; t += .5)
            {
                var p = source[i]+(source[(i+1)%4]-source[i])*(t/160);
                errors.Add((map.Forward(p)-Rotate(p)).Length);
            }
        }
        string prefix = Path.Combine(directory, fixture+"-"+method+"-"+borderStep);
        using (var file = new BinaryWriter(File.Open(prefix+".xy", FileMode.CreateNew)))
        {
            for (int y = 0; y <= Size; y += step)
            for (int x = 0; x <= Size; x += step)
            {
                var p = new Point(x,y);
                var dest = map.Forward(p);
                if ((x == 0 || x == Size || y == 0 || y == Size) && dest != p)
                    throw new Exception("Moving border");
                file.Write(dest.X);
                file.Write(dest.Y);
            }
        }
        void Save(string name, byte[] bytes)
        {
            using var file = File.Open(prefix+"-"+name+".rgb",FileMode.CreateNew);
            file.Write(bytes);
        }
        Save("grid",first);
        if (fixture is "bows" or "fine" or "dense")
            foreach (var path in Directory.GetFiles(directory, "*.input"))
                Save(Path.GetFileNameWithoutExtension(path), Renderer.Render(map,File.ReadAllBytes(path)));
        Console.WriteLine(JsonSerializer.Serialize(new {
            method, fixture, step, borderStep, prepare, update = Median(times), p95 = P95(times),
            render = Median(renders), render95 = P95(renders), peak,
            hardMean = hard.Average(), hardMax = hard.Max(), protection,
            hardPass = hard.Max() <= 1e-7 && protection <= 1e-7,
            betweenMean = errors.Average(), betweenMax = errors.Max(), minDet = map.MinimumAreaRatio
        }));
    }
}
