using CurveWarp.Geometry;
using CurveWarp.Deformation;
using CurveWarp.Imaging;
using System.Diagnostics;

static class Scenarios
{
    internal const int Size = 512, Step = 8;
    internal static Point Source(double x, int line) => new(x, 128 * line +
        (x == Size ? 0 : (2-line) * 12 * Math.Sin(Math.PI*x/Size)));
    internal static Point Edge(double y) => new(340 + 6*Math.Sin(Math.PI*(y-304)/144), y);
    internal static Point[] Trace(int line) => Enumerable.Range(0, Size/Step+1)
        .Select(i => Source(i*Step, line)).ToArray();
    internal static Point[] Target(int line) => Trace(line).Select(p => new Point(p.X, 128*line)).ToArray();

    internal static (Point[] Source, Point[] Target) Bows(bool dense)
    {
        Point[] source = [..Trace(1), ..Trace(3), ..Trace(2)];
        Point[] target = [..Target(1), ..Target(3), ..Target(2)];
        if (!dense) return (source, target);
        var extra = new[] { 64, 192, 320, 448 }
            .SelectMany(y => Trace(2).Select(p => new Point(p.X, y))).ToArray();
        var distorted = extra.Select(p => p.X == Size ? p :
            new Point(p.X, p.Y + 12*Math.Sin(Math.PI*p.X/Size)*Math.Sin(2*Math.PI*p.Y/Size)));
        return ([..source, ..distorted], [..target, ..extra]);
    }

    internal static (Point[] Source, Point[] Target) Mixed()
    {
        var edge = Enumerable.Range(0,19).Select(i => Edge(304+i*8)).ToArray();
        return ([..Trace(1), ..edge, ..Trace(2)],
            [..Target(1), ..edge.Select(p => new Point(340,p.Y)), ..Target(2)]);
    }

    static void Require(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
    }

    static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    static void Measure(Mapping map, int line)
    {
        double max = 0, sum = 0;
        for (int i = 0; i < Size*2; i++)
        {
            double x = .25 + i*.5;
            double error = (map.Forward(Source(x, line)) - new Point(x, line*128)).Length;
            max = Math.Max(max, error);
            sum += error;
        }
        double mean = sum / (2*Size);
        Console.WriteLine($"line {line} mean {mean:G5} max {max:G5} px, min det {map.MinimumAreaRatio:F5}");
        Require(mean <= .1 && max <= .5 && (line != 2 || max < 1e-7), "Intermediate error");
    }

    internal static byte[] Pattern()
    {
        var image = new byte[Size*Size*3];
        for (int y = 0; y < Size; y++)
        for (int x = 0; x < Size; x++)
        {
            int i = (y*Size+x)*3;
            byte value = (byte)(((x/16 + y/16)%2 == 0) ? 54 : 90);
            image[i] = image[i+1] = image[i+2] = value;
            for (int line = 1; line <= 3; line++)
                if (Math.Abs(y+.5 - Source(x+.5, line).Y) < 2) image[i+line-1] = 255;
        }
        return image;
    }

    // Compare the entire field with the known photo distortion between traces.
    static void FieldError(Mapping map, int step)
    {
        double sum = 0, max = 0;
        for (double y = .5; y < Size; y++)
        for (double x = .5; x < Size; x++)
        {
            double offset = 12*Math.Sin(Math.PI*x/Size)*Math.Sin(2*Math.PI*y/Size);
            double error = (map.Forward(new(x,y+offset))-new Point(x,y)).Length;
            sum += error;
            max = Math.Max(max,error);
        }
        Console.WriteLine($"step {step} field mean {sum/(Size*Size):F5} max {max:F5} px");
    }

    public static void Run(string directory)
    {
        PreparedWarp Prepare(Point[] points) => new(Size, Size, Step, points);
        var horizon = Prepare(Trace(1)).Solve(Target(1));
        Measure(horizon, 1);
        // Break reflection symmetry and exercise both displacement components.
        var mixedPair = Mixed();
        var mixed = Prepare(mixedPair.Source).Solve(mixedPair.Target);
        Measure(mixed, 1);
        Measure(mixed, 2);
        var midpoint = new Point(256,256);
        double drift = (horizon.Forward(midpoint)-midpoint).Length;
        Require(drift > 1, "Protection control must move");
        var errors = Enumerable.Range(0,288).Select(i => 304.25 + i*.5)
            .Select(y => (mixed.Forward(Edge(y))-new Point(340,y)).Length).ToArray();
        Console.WriteLine($"vertical mean {errors.Average():G5} max {errors.Max():G5} px, " +
            $"unprotected center drift {drift:F3} px");
        Require(errors.Average() <= .1 && errors.Max() <= .5, "Vertical correction");
        var (source, target) = Bows(false);
        var timer = Stopwatch.StartNew();
        var warp = Prepare(source);
        double prepare = timer.Elapsed.TotalMilliseconds;
        var identity = warp.Solve(source);
        Require(identity.Identity, "Zero field");
        timer.Restart();
        var map = warp.Solve(target);
        double update = timer.Elapsed.TotalMilliseconds;
        foreach (int line in new[] { 1, 3, 2 }) Measure(map, line);
        FieldError(map, Step);
        // Hold the source samples fixed and refine only the mesh.
        FieldError(new PreparedWarp(Size, Size, Step/2, source).Solve(target), Step/2);
        var extra = Bows(true);
        var dense = Prepare(extra.Source).Solve(extra.Target);
        Console.Write("Four additional traces, ");
        FieldError(dense, Step);
        for (int x = 0; x <= Size; x++)
            foreach (Point p in new Point[] { new(x,0), new(x,Size), new(0,x), new(Size,x) })
                Require(map.Forward(p) == p, "Fixed edge");

        var reversed = Prepare(source.Reverse().ToArray()).Solve(target.Reverse().ToArray());
        for (int i = 0; i < 20; i++)
            warp.Solve(source.Select((p,j) => p + (target[j]-p)*(i/20.0)).ToArray());
        var repeat = warp.Solve(target);
        Require(warp.Solve(source).Identity, "Reset");
        var invalid = target.ToArray();
        invalid[10] = new(double.NaN, 0);
        Reject<ArgumentException>(() => warp.Solve(invalid));
        invalid[10] = new(80, 310);
        try
        {
            warp.Solve(invalid);
            throw new Exception("Accepted foldover");
        }
        catch (ArithmeticException e) when (e.Message.StartsWith("Foldover"))
        {
            Console.WriteLine($"Rejected {e.Message}");
        }
        Reject<ArgumentException>(() => Prepare([new(0,5)]).Solve([new(1,5)]));
        var duplicate = Prepare([new(50,50),new(50,50)]);
        Reject<ArgumentException>(() => duplicate.Solve([new(51,50),new(52,50)]));
        Require((duplicate.Solve([new(51,50),new(51,50)]).Forward(new(50,50))
            - new Point(51,50)).Length < 1e-7, "Horizontal displacement");
        Reject<OperationCanceledException>(() => warp.Solve(target, new(true)));

        var original = Pattern();
        Require(Renderer.Render(identity, original).SequenceEqual(original), "Identity pixels");
        Reject<OperationCanceledException>(() => Renderer.Render(map, original, token: new(true)));
        byte[] sample = new byte[3];
        byte[] colors = [0,0,0, 100,0,0, 0,200,0, 0,0,240];
        Renderer.Sample<byte>(colors,2,2,new(1,1),Sampling.Bilinear,sample);
        Require(sample.SequenceEqual(new byte[] {25,50,60}), "Bilinear");
        Renderer.Sample<byte>(colors,2,2,new(2,0),Sampling.Nearest,sample);
        Require(sample.SequenceEqual(new byte[] {100,0,0}), "Clamp");
        var single = Renderer.Render(horizon, original);
        timer.Restart();
        var output = Renderer.Render(map, original);
        double render = timer.Elapsed.TotalMilliseconds;
        Require(!output.SequenceEqual(original), "No visible correction");
        Require(output.SequenceEqual(Renderer.Render(repeat, original)), "Repeated edits");
        Require(output.SequenceEqual(Renderer.Render(reversed, original)), "Order");
        Require(original.SequenceEqual(Pattern()), "Immutable original");
        for (int x = 0; x < Size; x++)
        for (int line = 1; line <= 3; line++)
        {
            int center = line*128;
            int Index(int y) => 3*(Size*y+x)+line-1;
            Require(output[Index(center-1)] >= 250 && output[Index(center)] >= 250 &&
                output[Index(center+3)] < 110, "Rendered feature");
        }
        Console.WriteLine($"prepare {prepare:F2} update {update:F2} render {render:F2} ms, " +
            $"trial peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
        Directory.CreateDirectory(directory);
        void Save(string name, byte[] bytes)
        {
            using var file = File.Open(Path.Combine(directory, name+".rgb"), FileMode.CreateNew);
            file.Write(bytes);
        }
        Save("original", original);
        Save("horizon", single);
        Save("corrected", output);
        string photo = Path.Combine(directory, "distorted.rgb");
        if (File.Exists(photo))
        {
            var rgb = File.ReadAllBytes(photo);
            Save("bilinear", Renderer.Render(map, rgb));
            Save("nearest", Renderer.Render(map, rgb, Sampling.Nearest));
            Save("dense", Renderer.Render(dense, rgb));
        }
        Console.WriteLine("PASS");
    }
}
