using CurveWarp.Geometry;
using CurveWarp.Numerics;

namespace CurveWarp.Deformation;

public sealed class ConstraintConflictException(Point point,Point achieved,Point requested)
    : ArgumentException($"Incompatible or unresolved constraint at {point}, achieved {achieved}, requested {requested}.")
{
    public Point Location { get; }=point;
    public IReadOnlyList<int> CurveNumbers { get; internal set; }=[];
    public bool FixedEdge { get; internal set; }
}

// The mesh and bending energy are fixed by image geometry and protection.
// Each sampled moving constraint eliminates one variable if independent.
// The resulting matrix is a congruence Z^T Q Z with full column rank Z.
internal sealed class ConstrainedBending : ISparseSystem
{
    private sealed record Rule(int Sample, int Pivot, double Divisor, Weight[] Earlier,
        Weight[] Substitution, Weight[] Coupling);
    private readonly ConformingMesh mesh;
    private readonly BendingSystem energy;
    private readonly Point[] samples;
    private readonly InfluencePlan? influence;
    private readonly List<Rule> rules = new();
    private readonly int[] remaining;
    private readonly ISparseMatrix? matrix;
    private readonly IFactor? factor;
    private readonly Dictionary<int,double>[] rows;
    public int Size => remaining.Length;
    public int Free => Size;

    public ConstrainedBending(ConformingMesh mesh, BendingSystem energy, Point[] samples, CancellationToken token,
        InfluencePlan? influence=null)
    {
        this.mesh = mesh;
        this.energy = energy;
        this.samples = samples;
        this.influence=influence;
        rows = Enumerable.Range(0,energy.Size).Select(_ => new Dictionary<int,double>()).ToArray();
        foreach (var (i,j,value) in energy.Entries()) rows[i].Add(j,value);
        influence?.AddDiagonal(energy,rows);
        var removed = new bool[energy.Size];
        foreach (int n in Enumerable.Range(0,samples.Length).OrderBy(i => samples[i].X).ThenBy(i => samples[i].Y))
        {
            token.ThrowIfCancellationRequested();
            var p = samples[n];
            var face = mesh.Locate(p);
            var (u,v) = mesh.Source(face).Coordinates(p);
            var coefficients = new Dictionary<int,double>();
            Add(coefficients,energy.Index(face.A),1-u-v);
            Add(coefficients,energy.Index(face.B),u);
            Add(coefficients,energy.Index(face.C),v);
            var earlier = new List<Weight>();
            foreach (var r in rules)
            {
                if (!coefficients.Remove(r.Pivot,out double w)) continue;
                earlier.Add(new(r.Pivot,w));
                foreach (var term in r.Substitution) Add(coefficients,term.Vertex,w*term.Value);
            }
            // Dependent equations are verified against their requested values
            // after back substitution. No diagonal regularization or penalties.
            if (coefficients.Count == 0) continue;
            var (i,divisor) = coefficients.MaxBy(pair => Math.Abs(pair.Value));
            if (Math.Abs(divisor) < 1e-10) continue;
            coefficients.Remove(i);
            var weights = coefficients.Select(t => new Weight(t.Key,-t.Value/divisor)).ToArray();
            removed[i] = true;
            double diagonal = rows[i][i];
            rows[i].Remove(i);
            var coupling = new Dictionary<int,double>(rows[i]);
            foreach (var (j,w) in weights) Add(coupling,j,diagonal*w);
            foreach (var (j,q) in rows[i])
            {
                rows[j].Remove(i);
                foreach (var (k,w) in weights)
                {
                    Add(rows[j],k,q*w);
                    Add(rows[k],j,q*w);
                }
            }
            foreach (var (j,w) in weights)
            foreach (var (k,z) in weights) Add(rows[j],k,diagonal*(w*z));
            rows[i].Clear();
            rules.Add(new(n,i,divisor,earlier.ToArray(),weights,
                coupling.Select(t => new Weight(t.Key,t.Value)).ToArray()));
        }
        remaining = Enumerable.Range(0,energy.Size).Where(i => !removed[i]).ToArray();
        if (Size > 0)
        {
            matrix = new CSparseAdapter(this);
            token.ThrowIfCancellationRequested();
            factor = matrix.Factor(ata:false);
            token.ThrowIfCancellationRequested();
        }
    }

    private static void Add(Dictionary<int,double> row, int i, double value)
    {
        if (i < 0 || value == 0) return;
        double sum = row.GetValueOrDefault(i)+value;
        if (sum == 0) row.Remove(i);
        else row[i] = sum;
    }

    public IEnumerable<(int,int,double)> Entries()
    {
        var index = new int[energy.Size];
        for (int i = 0; i < Size; i++) index[remaining[i]] = i;
        for (int i = 0; i < Size; i++)
            foreach (var (j,q) in rows[remaining[i]]) yield return (i,index[j],q);
    }

    private Point[] LinearSolve(Point[]? targets, Point[] rhs, CancellationToken token)
    {
        var d = new Point[energy.Size];
        foreach (var r in rules)
        {
            var b = targets == null ? default : targets[r.Sample]-samples[r.Sample];
            foreach (var (j,w) in r.Earlier) b -= d[j]*w;
            b *= 1/r.Divisor;
            d[r.Pivot] = b;
            foreach (var (j,w) in r.Substitution) rhs[j] += rhs[r.Pivot]*w;
            foreach (var (j,q) in r.Coupling) rhs[j] -= b*q;
        }
        if (factor != null && matrix != null)
        {
            double[] x = new double[Size], y = new double[Size];
            double[] dx = new double[Size], dy = new double[Size];
            for (int i = 0; i < Size; i++) (x[i],y[i]) = rhs[remaining[i]];
            token.ThrowIfCancellationRequested();
            factor.Solve(x,dx);
            token.ThrowIfCancellationRequested();
            factor.Solve(y,dy);
            matrix.Check(x,dx,out _);
            matrix.Check(y,dy,out _);
            for (int i = 0; i < Size; i++) d[remaining[i]] = new(dx[i],dy[i]);
        }
        for (int i = rules.Count-1; i >= 0; i--)
        {
            var r = rules[i];
            foreach (var (j,w) in r.Substitution) d[r.Pivot] += d[j]*w;
        }
        return d;
    }

    public Mapping Solve(Point[] targets, CancellationToken token, MetricBending? metric, out int iterations)
    {
        var rhs=new Point[energy.Size];
        influence?.AddLoads(energy,samples,targets,rhs);
        var d = LinearSolve(targets,rhs,token);
        iterations = 0;
        if (metric != null)
        {
            // Start every edit from the canonical reference solution. Project
            // each correction into ker(C) using the same cached Cholesky.
            var change = new Point[d.Length];
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var correction = LinearSolve(null,metric.Gradient(d),token);
                double max = 0;
                for (int i = 0; i < d.Length; i++)
                {
                    max = Math.Max(max,correction[i].Length);
                    change[i] = change[i]*.1-correction[i];
                }
                iterations++;
                if (max <= 1e-7) break;
                for (int i = 0; i < d.Length; i++) d[i] += change[i];
                if (iterations >= 40) throw new ArithmeticException($"Metric iteration unresolved ({max}).");
            }
        }
        Point Get(int vertex)
        {
            int k = energy.Index(vertex);
            return k < 0 ? default : d[k];
        }
        for (int i = 0; i < targets.Length; i++)
        {
            var face = mesh.Locate(samples[i]);
            var (u,v) = mesh.Source(face).Coordinates(samples[i]);
            var moved = samples[i]+Get(face.A)*(1-u-v)+Get(face.B)*u+Get(face.C)*v;
            if (!((moved-targets[i]).Length <= 1e-7))
                throw new ConstraintConflictException(samples[i],moved,targets[i]);
        }
        return new Mapping(mesh,Get);
    }
}
