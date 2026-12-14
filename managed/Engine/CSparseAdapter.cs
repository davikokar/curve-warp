using CSparse;
using CSparse.Double;
using CSparse.Double.Factorization;
using CurveWarp.Deformation;

namespace CurveWarp.Numerics;

internal sealed class CSparseAdapter(ISparseSystem system) : ISparseMatrix
{
    private readonly CSparse.Storage.CompressedColumnStorage<double> matrix =
        SparseMatrix.OfIndexed(system.Size, system.Size, system.Entries());

    public int NonZeros => matrix.NonZerosCount;

    public IFactor Factor(bool ata = false)
    {
        if (system is BendingSystem or ConstrainedBending)
            return new ReducedFactor(SparseCholesky.Create(matrix,ColumnOrdering.MinimumDegreeAtPlusA));
        return new Factorization(SparseLU.Create(matrix,
            ata ? ColumnOrdering.MinimumDegreeAtA : ColumnOrdering.MinimumDegreeAtPlusA, 1.0));
    }

    private sealed class ReducedFactor(SparseCholesky cholesky) : IFactor
    {
        public int NonZeros => cholesky.NonZerosCount;
        public void Solve(double[] rhs, double[] output) => cholesky.Solve(rhs, output);
    }

    private sealed class Factorization(SparseLU lu) : IFactor
    {
        public int NonZeros => lu.NonZerosCount;
        public void Solve(double[] rhs, double[] output) => lu.Solve(rhs, output);
    }

    public double Check(double[] rhs, double[] result, out double hard)
    {
        var product = new double[result.Length];
        matrix.Multiply(result, product);
        double max = 0, scale = 0;
        hard = 0;
        for (int i = 0; i < product.Length; i++)
        {
            double error = Math.Abs(product[i] - rhs[i]);
            max = Math.Max(max, error);
            if (i >= system.Free) hard = Math.Max(hard, error);
            scale = Math.Max(scale, Math.Abs(rhs[i]));
        }
        // ||A x - b||inf / max(1, ||b||inf)
        double relative = max / Math.Max(1, scale);
        if (!double.IsFinite(relative) || relative > 1e-7 || hard > 1e-7)
            throw new ArithmeticException($"Residual {relative}, hard {hard}");
        return relative;
    }
}
