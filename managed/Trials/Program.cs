using System.Diagnostics;
using System.Globalization;
using CurveWarp.Deformation;
using CurveWarp.Numerics;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["antialias",var aaDirectory])
{
    AntiAliasTrial.Run(aaDirectory);
    return;
}
if (args is ["prior", var group, var priorMode, var inputFolder, var image])
{
    ShapeTrial.Run(group,priorMode,inputFolder,image);
    return;
}
if (args is ["shape", var shape, var policy, var location])
{
    ShapeTrial.Run(shape,policy,location);
    return;
}
if (args is ["history", var order, var destination])
{
    HistoryTrial.Run(order,destination);
    return;
}
if (args is ["bezier", "test"])
{
    BezierTrial.Tests();
    return;
}
if (args is ["bezier", var mode, var path])
{
    BezierTrial.Run(mode,path);
    return;
}
if (args is ["continuous", "test"])
{
    ContinuousTrial.Tests();
    return;
}
if (args is ["continuous", var variant, var scenario, var folder])
{
    ContinuousTrial.Run(variant, scenario, folder);
    return;
}
if (args is ["compare", var method, var fixture, var output, var borderStep])
{
    Comparison.Run(method, fixture, output, int.Parse(borderStep));
    return;
}
if (args is ["test", var directory])
{
    Scenarios.Run(directory);
    return;
}
if (args.Length != 3 || args[0] != "bench" || args[2] is not ("plus" or "ata"))
    throw new ArgumentException("Expected bench <fixture> plus|ata");

using var input = new BinaryReader(File.OpenRead(args[1]));
int width = input.ReadInt32(), height = input.ReadInt32(), rows = input.ReadInt32();
int nx = width - 2, ny = height - 2, n = nx * ny;
var indices = Enumerable.Range(0, rows).Select(_ => input.ReadInt32()).ToArray();
var targets = Enumerable.Range(0, rows * 2).Select(_ => input.ReadDouble()).ToArray();

var timer = Stopwatch.StartNew();
var c = indices.Select(i => new Weight[] { new(i, .5), new(i+1, .3), new(i+nx+1, .2) }).ToArray();
var matrix = new CSparseAdapter(new SystemMatrix(nx, ny, c));
double[][] rhs = [new double[n+rows], new double[n+rows]];
double[][] result = [new double[n+rows], new double[n+rows]];
double assembly = timer.Elapsed.TotalMilliseconds;
timer.Restart();
var lu = matrix.Factor(args[2] == "ata");
double factor = timer.Elapsed.TotalMilliseconds;
double hard = 0, relative = 0;
var times = new List<double>();
for (int frame = 1; frame <= 31; frame++)
{
    for (int j = 0; j < rows; j++)
    for (int k = 0; k < 2; k++)
        rhs[k][n+j] = targets[2*j+k] * frame / 31;

    timer.Restart();
    lu.Solve(rhs[0], result[0]);
    lu.Solve(rhs[1], result[1]);
    timer.Stop();
    if (frame > 1) times.Add(timer.Elapsed.TotalMilliseconds);
    for (int k = 0; k < 2; k++)
    {
        relative = Math.Max(relative, matrix.Check(rhs[k], result[k], out double error));
        hard = Math.Max(hard, error);
    }
}
times.Sort();
double median = (times[14] + times[15]) / 2, p95 = .45 * times[27] + .55 * times[28];
double peak = Process.GetCurrentProcess().PeakWorkingSet64 / 1048576.0;
double diff = 0;
foreach (var column in result)
foreach (double value in column)
    diff = Math.Max(diff, Math.Abs(value - input.ReadDouble()));
if (!(diff <= 1e-7)) throw new ArithmeticException($"Reference mismatch {diff}");
Console.WriteLine($"{width}x{height},{rows},{args[2]},{n},{matrix.NonZeros},{lu.NonZeros}," +
    $"{assembly:F2},{factor:F2},{median:F3},{p95:F3},{hard:E2},{relative:E2},{peak:F1},{diff:E2}");
