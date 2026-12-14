using CurveWarp.Geometry;

namespace CurveWarp.Deformation;

// Apply the same FE energy in the current deformed geometry, without
// changing connectivity, correspondence rows or the reference factor.
internal sealed class MetricBending
{
    private readonly Face[] faces;
    private readonly Point[] source;
    private readonly int[] index;
    private readonly bool[] boundary;
    private readonly double scale;
    private readonly record struct Weights(double A, double B, double C);

    public MetricBending(ConformingMesh mesh, BendingSystem energy, int spacing)
    {
        faces = mesh.Faces().ToArray();
        var ids = Enumerable.Range(0,mesh.Count);
        source = ids.Select(mesh.Vertex).ToArray();
        index = ids.Select(energy.Index).ToArray();
        boundary = ids.Select(mesh.Boundary).ToArray();
        scale = spacing*spacing;
    }

    public Point[] Gradient(Point[] d)
    {
        var v = new Point[source.Length];
        var mass = new double[v.Length];
        var k = new Weights[faces.Length];
        for (int i = 0; i < v.Length; i++) if (index[i]>=0) v[i] = d[index[i]];
        for (int j = 0; j < faces.Length; j++)
        {
            var (a,b,c) = faces[j];
            var u = source[b]+v[b]-(source[a]+v[a]);
            var w = source[c]+v[c]-(source[a]+v[a]);
            double area = Point.Cross(u,w);
            if (!(area > 0)) throw new ArithmeticException("Invalid intermediate metric.");
            mass[a] += area/6;
            mass[b] += area/6;
            mass[c] += area/6;
            double dot = u.X*w.X+u.Y*w.Y;
            k[j] = new(dot/(2*area),(u.X*u.X+u.Y*u.Y-dot)/(2*area),
                (w.X*w.X+w.Y*w.Y-dot)/(2*area));
        }
        var lap = Multiply(v);
        for (int i = 0; i < v.Length; i++)
            lap[i] = boundary[i] ? default : lap[i]*(scale/mass[i]);
        var result = Multiply(lap);
        var free = new Point[d.Length];
        for (int i = 0; i < v.Length; i++) if (index[i]>=0) free[index[i]] = result[i];
        return free;

        Point[] Multiply(Point[] input)
        {
            var output = new Point[input.Length];
            for (int j = 0; j < faces.Length; j++)
            {
                var (a,b,c) = faces[j];
                var (x,y,z) = k[j];
                var ab = (input[a]-input[b])*z;
                var bc = (input[b]-input[c])*x;
                var ca = (input[c]-input[a])*y;
                output[a] += ab-ca;
                output[b] += bc-ab;
                output[c] += ca-bc;
            }
            return output;
        }
    }
}
