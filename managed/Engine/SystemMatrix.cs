namespace CurveWarp.Deformation;

internal readonly record struct Weight(int Vertex, double Value);

internal interface IFactor
{
    int NonZeros { get; }
    void Solve(double[] rhs, double[] output);
}

internal interface ISparseMatrix
{
    IFactor Factor(bool ata);
    double Check(double[] rhs, double[] result, out double hard);
}

internal interface ISparseSystem
{
    int Size { get; }
    int Free { get; }
    IEnumerable<(int, int, double)> Entries();
}

internal sealed class SystemMatrix(int nx, int ny, Weight[][] constraints) : ISparseSystem
{
    public int Free => nx * ny;
    public int Size => Free + constraints.Length;

    // Square the five-point Laplacian AFTER eliminating the fixed boundary.
    public IEnumerable<(int, int, double)> Entries()
    {
        for (int i = 0; i < Free; i++)
        {
            int x = i % nx, y = i / nx;
            int degree = (x > 0 ? 1 : 0) + (x + 1 < nx ? 1 : 0)
                       + (y > 0 ? 1 : 0) + (y + 1 < ny ? 1 : 0);
            yield return (i, i, 16 + degree);
            for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int distance = Math.Abs(dx) + Math.Abs(dy);
                if (distance is 0 or > 2 || x + dx < 0 || x + dx >= nx ||
                    y + dy < 0 || y + dy >= ny) continue;
                yield return (i, i + dy * nx + dx, distance == 1 ? -8 : dx * dy == 0 ? 1 : 2);
            }
        }
        for (int j = 0; j < constraints.Length; j++)
        foreach (var w in constraints[j])
        {
            yield return (Free + j, w.Vertex, w.Value);
            yield return (w.Vertex, Free + j, w.Value);
        }
    }
}
