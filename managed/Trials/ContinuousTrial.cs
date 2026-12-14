using CurveWarp.Deformation;
using CurveWarp.Geometry;
using CurveWarp.Imaging;
using System.Diagnostics;
using System.Text.Json;
using static Scenarios;

static class ContinuousTrial
{
    static void Check(bool value, string name)
    {
        if (!value) throw new Exception(name);
    }

    static double Offset(double x, double y, double center)
    {
        double span = y <= center ? center : Size-center;
        return x == Size ? 0 : 12*span/256*Math.Sin(Math.PI*x/Size)*
            (y <= center ? Math.Sin(Math.PI*y/span) : -Math.Sin(Math.PI*(y-center)/span));
    }

    static Point[] Line(double y) => Trace(2).Select(p => new Point(p.X,y)).ToArray();

    public static void Tests()
    {
        static void Reject<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception("Expected " + typeof(T).Name);
        }

        static void Verify(Mapping map, Point[] source, Point[] target)
        {
            for (int i = 1; i < source.Length; i++)
            for (int j = 0; j <= 101; j++)
            {
                double t = j/101.0;
                var p = source[i-1]*(1-t)+source[i]*t;
                var q = target[i-1]*(1-t)+target[i]*t;
                Check((map.Forward(p)-q).Length <= 1e-8, "Independent subedge check");
            }
        }

        Point[] oblique = [new(13.25,62.1),new(40,49.5),new(75.75,53),new(117,71.25)];
        Point[] vertical = [new(64,10),new(64,36)];
        Point[] moved = [new(65,11),new(65,35)];
        var warp = new PreparedPolylineWarp(128,96,8,[vertical],[oblique]);
        var map = warp.Solve([moved]);
        Verify(map,oblique,oblique);
        Verify(map,vertical,moved);
        Renderer.Render(map,new byte[128*96*3]);
        Reject<ArgumentException>(() => warp.Solve([[new(64,double.NaN),new(64,36)]]));
        Reject<ArgumentException>(() => warp.Solve([]));
        Reject<ArgumentException>(() => warp.Solve([[new(64,10)]]));
        Reject<OperationCanceledException>(() => warp.Solve([moved],new(true)));
        Reject<OperationCanceledException>(() => new PreparedPolylineWarp(128,96,8,[vertical],[],new(true)));
        Reject<ArgumentException>(() => new PreparedPolylineWarp(128,96,8,[],[[new(1,1),new(1,1)]]));
        Reject<ArithmeticException>(() => warp.Solve([[new(64,10),new(64,10)]]));
        Verify(map,oblique,oblique);

        Point[] h = [new(12,48),new(116,48)];
        Point[] v = [new(64,8),new(64,88)];
        Point[] shift = [new(64,9),new(64,89)];
        Point[] stretch = [new(64,9),new(64,87)];
        var crossing = new PreparedPolylineWarp(128,96,8,[v],[h]);
        Reject<ArgumentException>(() => crossing.Solve([shift]));
        Verify(crossing.Solve([stretch]),h,h);
        var overlap = new PreparedPolylineWarp(128,96,8,[h],[[new(42,48),new(87,48)]]);
        Reject<ArgumentException>(() => overlap.Solve([[new(12,49),new(116,49)]]));
        Check(overlap.Solve([h]).Identity,"Compatible overlap");
        var border = new PreparedPolylineWarp(128,96,8,[[new(0,12),new(120,12)]],[]);
        Reject<ArgumentException>(() => border.Solve([[new(1,12),new(120,12)]]));
        var shared = new PreparedPolylineWarp(128,96,8,[v,h],[]);
        Point[] shiftedH = [new(12,49),new(116,49)];
        var both = shared.Solve([shift,shiftedH]);
        Verify(both,h,shiftedH);
        Verify(both,v,shift);
        var reordered = new PreparedPolylineWarp(128,96,8,[h,v],[]).Solve([shiftedH,shift]);
        for (double y = .5; y < 96; y += 3)
        for (double x = .5; x < 128; x += 3)
            Check((both.Forward(new(x,y))-reordered.Forward(new(x,y))).Length < 1e-8,"Order independence");
        // Changing input storage after preparation cannot change the source.
        vertical[0] = new(0,0);
        Verify(warp.Solve([moved]),[new(64,10),new(64,36)],moved);
        for (int k = 0; k < 16; k++)
        {
            Point[] line = [new(5.25,43.5+k*2), new(121.125,84.75-k*2.75)];
            var candidate = new PreparedPolylineWarp(128,96,8,[[new(24,16),new(104,16)]],[line]);
            Verify(candidate.Solve([[new(24,17),new(104,18)]]),line,line);
        }
        Console.WriteLine("Continuous tests passed");
    }

    public static void Run(string method, string fixture, string folder)
    {
        int spacing = fixture == "fine" ? 4 : Step;
        double center = fixture switch
        {
            "mixed" or "shifted" => 252,
            "bows" or "dense" or "fine" => 256,
            "pixels" => 252.5,
            _ => throw new ArgumentException("Unknown fixture")
        };
        Point[][] src, dst;
        if (fixture == "mixed")
        {
            var pair = Mixed();
            src = [pair.Source[..65],pair.Source[65..84]];
            dst = [pair.Target[..65],pair.Target[65..84]];
        }
        else if (center == 256)
        {
            var (p,q) = Bows(fixture == "dense");
            src = p.Chunk(65).Where((_,i) => i != 2).ToArray();
            dst = q.Chunk(65).Where((_,i) => i != 2).ToArray();
        }
        else
        {
            dst = [Line(center/2),Line((center+Size)/2)];
            src = dst.Select(line => line.Select(p => new Point(p.X,p.Y+Offset(p.X,p.Y,center))).ToArray()).ToArray();
        }
        Point[][] protection = method == "strip" ? [Line(248),Line(256)] : [Line(center)];
        var pattern = Pattern();
        var timer = Stopwatch.StartNew();
        Func<Point[][],Mapping> solve;
        int vertices;
        if (method == "continuous")
        {
            var warp = new PreparedPolylineWarp(Size,Size,spacing,src,protection);
            solve = t => warp.Solve(t);
            vertices = warp.VertexCount;
        }
        else if (method is "sampled" or "strip")
        {
            Point[] Flat(Point[][] a) => a.Concat(protection).SelectMany(line => line).ToArray();
            var warp = new PreparedWarp(Size,Size,spacing,Flat(src));
            solve = t => warp.Solve(Flat(t));
            vertices = (Size/spacing+1)*(Size/spacing+1);
        }
        else throw new ArgumentException("Unknown method.");
        double prepare = timer.Elapsed.TotalMilliseconds;
        var first = solve(dst);
        byte[] pixels = Renderer.Render(first,pattern);
        double[] updates = new double[30], renders = new double[30];
        for (int frame = 0; frame < updates.Length; frame++)
        {
            var edit = src.Select((line,i) => line.Select((p,j) =>
                p+(dst[i][j]-p)*((frame+1)/30.0)).ToArray()).ToArray();
            timer.Restart();
            var current = solve(edit);
            updates[frame] = timer.Elapsed.TotalMilliseconds;
            timer.Restart();
            Renderer.Render(current,pattern);
            renders[frame] = timer.Elapsed.TotalMilliseconds;
        }
        double peak = Process.GetCurrentProcess().PeakWorkingSet64/1048576.0;
        Array.Sort(updates);
        Array.Sort(renders);
        Check(solve(src).Identity, "Reset");
        var map = solve(dst);
        Check(Renderer.Render(map,pattern).SequenceEqual(pixels), "Repeated edits");
        if (method == "continuous")
        {
            using var file = new BinaryWriter(File.Open(Path.Combine(folder,fixture+".mesh"),FileMode.CreateNew));
            foreach (var (a,b) in map.Triangles())
            {
                foreach (var p in new[] { a.A,a.B,a.C,b.A,b.B,b.C })
                {
                    file.Write(p.X);
                    file.Write(p.Y);
                }
            }
        }
        double drift = 0, curve = 0, nearby = 0, analytic = 0;
        for (double x = 0; x <= Size; x += .125)
        {
            var p = new Point(x,center);
            drift = Math.Max(drift,(map.Forward(p)-p).Length);
            var q = new Point(x,center-1);
            nearby = Math.Max(nearby,(map.Forward(q)-q).Length);
        }
        for (int i = 0; i < src.Length; i++)
        for (int j = 1; j < src[i].Length; j++)
        for (int k = 0; k <= 64; k++)
        {
            double t = k/64.0;
            var p = src[i][j-1]*(1-t)+src[i][j]*t;
            var q = dst[i][j-1]*(1-t)+dst[i][j]*t;
            curve = Math.Max(curve,(map.Forward(p)-q).Length);
            if (fixture != "mixed")
                analytic = Math.Max(analytic,(map.Forward(new(q.X,q.Y+Offset(q.X,q.Y,center)))-q).Length);
        }
        if (method == "continuous")
        {
            Check(drift <= 1e-7 && curve <= 1e-7,"Continuous geometry");
            Check(nearby > .001,"Unintended stationary band");
        }
        if (fixture == "pixels" && method == "continuous")
            Check(pixels.AsSpan(252*Size*3,Size*3).SequenceEqual(pattern.AsSpan(252*Size*3,Size*3)),
                "Protected pixel centers");
        double sum = 0, max = 0;
        int count = 0;
        if (fixture != "mixed")
        {
            for (double y = .5; y < Size; y++)
            for (double x = .5; x < Size; x++)
            {
                var ideal = new Point(x,y);
                double error = (map.Forward(new(x,y+Offset(x,y,center)))-ideal).Length;
                max = Math.Max(max,error);
                sum += error;
                count++;
            }
            foreach (string path in Directory.GetFiles(folder,fixture+"-*.input"))
            {
                var input = File.ReadAllBytes(path);
                var output = Renderer.Render(map,input);
                if (method == "continuous" && fixture == "pixels")
                    Check(output.AsSpan(252*Size*3,Size*3).SequenceEqual(input.AsSpan(252*Size*3,Size*3)),
                        "Protected photo row");
                using var file = File.Open(path+"."+method,FileMode.CreateNew);
                file.Write(output);
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(new {
            fixture,method,spacing,vertices,prepare,update=(updates[14]+updates[15])/2,
            p95=.45*updates[27]+.55*updates[28],render=(renders[14]+renders[15])/2,
            peak,drift,curve,nearby,analytic,fieldMean=sum/Math.Max(1,count),fieldMax=max,
            minDet=map.MinimumAreaRatio
        }));
    }
}
