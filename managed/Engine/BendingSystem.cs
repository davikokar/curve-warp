using CurveWarp.Geometry;

namespace CurveWarp.Deformation;

// Q = K^T M^-1 K. Omit exterior-boundary rows of K as in the regular trial.
// Keep interior pin rows in the energy, then eliminate the prescribed values.
// With fixed perimeter, zero gradient forces the zero field. Thus K is SPD,
// as are K^T M^-1 K (positive masses) and its free principal submatrix.
internal sealed class BendingSystem : ISparseSystem
{
    private readonly Dictionary<int,double>[] coefficients;
    private readonly int[] index;
    private readonly Weight[][] coupling;
    public int Free => coefficients.Length;
    public int Size => Free;
    public int Index(int vertex) => index[vertex];

    public BendingSystem(ConformingMesh mesh, bool[] pinned, double step, CancellationToken token,
        ShapePrior? prior = null)
    {
        int n = mesh.Count;
        var mass = new double[n];
        var stiffness = Rows(n);
        index = new int[n];
        int free = 0;
        for (int i = 0; i < n; i++) index[i] = pinned[i] ? -1 : free++;
        foreach (var f in mesh.Faces())
        {
            double area2 = mesh.Source(f).Area2;
            AddCorner(f.A,f.B,f.C,area2);
            AddCorner(f.B,f.C,f.A,area2);
            AddCorner(f.C,f.A,f.B,area2);
        }
        // Optional priors are only used for homogeneous perimeter and guard pins.
        int count = free+(prior?.TrackCount > 0 ? 1 : 0);
        coefficients = Rows(count);
        var fixedTerms = Rows(count);
        for (int k = 0; k < n; k++)
        {
            if ((k & 255) == 0) token.ThrowIfCancellationRequested();
            if (mesh.Boundary(k)) continue;
            double scale = step*step / mass[k];
            foreach (var (i,a) in stiffness[k])
            {
                int row = index[i];
                if (row < 0) continue;
                foreach (var (j,b) in stiffness[k])
                {
                    if (mesh.Boundary(j)) continue;
                    double value = scale*(a*b);
                    if (index[j] < 0) Add(fixedTerms[row],j,-value);
                    else Add(coefficients[row],index[j],value);
                }
            }
        }
        if (prior != null)
        {
            if (prior.Screen > 0)
                for (int i = 0; i < n; i++)
                    if (index[i]>=0) Add(coefficients[index[i]],index[i],step*step*prior.Screen*mass[i]);
            if (prior.Tension > 0)
            {
                foreach (var f in mesh.Faces())
                {
                    var (a,b,c) = mesh.Source(f);
                    double w = step*step*prior.Tension*prior.Weight((a+b+c)*(1.0/3));
                    Edge(f.A,f.B,a-c,b-c);
                    Edge(f.B,f.C,b-a,c-a);
                    Edge(f.C,f.A,c-b,a-b);
                    void Edge(int u,int v,Point p,Point q)
                    {
                        double cot = (p.X*q.X+p.Y*q.Y)/Point.Cross(p,q);
                        Penalty([new(index[u],1),new(index[v],-1)],.5*w*cot);
                    }
                }
            }
            if (prior.TrackCount > 0)
            {
                // One auxiliary amplitude per displacement component.
                // Its ridge makes the augmented system SPD even for flat tracks.
                Add(coefficients[free],free,.05);
                foreach (var (p,offset) in prior.Observations)
                {
                    var f = mesh.Locate(p);
                    var (u,v) = mesh.Source(f).Coordinates(p);
                    Penalty([new(index[f.A],1-u-v),new(index[f.B],u),
                        new(index[f.C],v),new(free,-offset)],.01*step*step/64);
                }
            }
        }
        coupling = fixedTerms.Select(row => row.Select(t => new Weight(t.Key,t.Value)).ToArray()).ToArray();

        void Penalty(ReadOnlySpan<Weight> equation,double weight)
        {
            if (weight==0) return;
            foreach (var (i,a) in equation)
            foreach (var (j,b) in equation)
                if (i>=0 && j>=0) Add(coefficients[i],j,weight*(a*b));
        }

        void AddCorner(int a, int b, int c, double area2)
        {
            mass[a] += area2/6;
            var u = mesh.Vertex(b)-mesh.Vertex(a);
            var v = mesh.Vertex(c)-mesh.Vertex(a);
            double w = .5*(u.X*v.X+u.Y*v.Y)/area2;
            if (w == 0) return;
            Add(stiffness[b],b,w);
            Add(stiffness[c],c,w);
            Add(stiffness[b],c,-w);
            Add(stiffness[c],b,-w);
        }
    }

    private static Dictionary<int,double>[] Rows(int n) =>
        Enumerable.Range(0,n).Select(_ => new Dictionary<int,double>()).ToArray();

    private static void Add(Dictionary<int,double> row, int j, double value) =>
        row[j] = row.GetValueOrDefault(j)+value;

    public IEnumerable<(int,int,double)> Entries()
    {
        for (int i = 0; i < Free; i++)
            foreach (var (j,value) in coefficients[i])
                if (value != 0) yield return (i,j,value);
    }

    public void RightHandSides(Point[] d, double[] x, double[] y)
    {
        for (int i = 0; i < Free; i++)
        foreach (var term in coupling[i])
        {
            x[i] += term.Value*d[term.Vertex].X;
            y[i] += term.Value*d[term.Vertex].Y;
        }
    }
}
