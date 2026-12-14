namespace CurveWarp.Geometry;

public readonly record struct Point(double X, double Y)
{
    public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y);
    public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);
    public static Point operator *(Point a, double b) => new(a.X * b, a.Y * b);
    public double Length => Math.Sqrt(X * X + Y * Y);
    internal static double Cross(Point a, Point b) => a.X * b.Y - a.Y * b.X;
}

internal readonly record struct Face(int A, int B, int C);

internal readonly record struct Triangle(Point A, Point B, Point C)
{
    public double Area2 => Point.Cross(B - A, C - A);

    public (double U, double V) Coordinates(Point p) =>
        (Point.Cross(p - A, C - A) / Area2, Point.Cross(B - A, p - A) / Area2);

    public Point At(double u, double v) => A + (B - A) * u + (C - A) * v;
}

internal interface IMesh
{
    int Width { get; }
    int Height { get; }
    int Count { get; }
    Point Vertex(int i);
    Triangle Source(Face f);
    Face Locate(Point p);
    IEnumerable<Face> Faces();
}

internal sealed class Grid : IMesh
{
    public int Width { get; }
    public int Height { get; }
    public readonly int Step, Columns, Rows;
    public int Count => Columns * Rows;

    public Grid(int width, int height, int step, bool partialEdges = false)
    {
        if (step <= 0 || width / step < 2 || height / step < 2 ||
            !partialEdges && (width % step != 0 || height % step != 0))
            throw new ArgumentException("Invalid mesh spacing for this image.");
        (Width, Height, Step) = (width, height, step);
        Columns = checked((width-1) / step + 2);
        Rows = checked((height-1) / step + 2);
        _ = checked(Columns * Rows);
    }

    public Point Vertex(int i) => new(Math.Min(Width, i % Columns * (double)Step),
        Math.Min(Height, i / Columns * (double)Step));
    public Triangle Source(Face f) => new(Vertex(f.A), Vertex(f.B), Vertex(f.C));

    public int FreeIndex(int i)
    {
        int x = i % Columns, y = i / Columns;
        if (x == 0 || x == Columns - 1 || y == 0 || y == Rows - 1) return -1;
        return (y - 1) * (Columns - 2) + x - 1;
    }

    private Face Cell(int i, bool upper) => upper
        ? new(i, i + 1, i + Columns + 1)
        : new(i, i + Columns + 1, i + Columns);

    public Face Locate(Point p)
    {
        if (!(p.X >= 0 && p.X <= Width && p.Y >= 0 && p.Y <= Height))
            throw new ArgumentOutOfRangeException(nameof(p));
        int x = Math.Min((int)p.X / Step, Columns - 2);
        int y = Math.Min((int)p.Y / Step, Rows - 2);
        double w = Math.Min(Step, Width-x*Step), h = Math.Min(Step, Height-y*Step);
        return Cell(x + Columns * y, (p.X-x*Step)*h >= (p.Y-y*Step)*w);
    }

    public IEnumerable<Face> Faces()
    {
        for (int y = 0; y < Rows - 1; y++)
        for (int x = 0; x < Columns - 1; x++)
        {
            yield return Cell(x + Columns * y, true);
            yield return Cell(x + Columns * y, false);
        }
    }
}
