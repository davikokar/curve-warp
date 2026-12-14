using CurveWarp.Geometry;

namespace CurveWarp.Deformation;

// Fixed original-coordinate guides mark cells once, before the first bind.
// Hash set membership alone affects output, so insertion order is immaterial.
internal sealed class Refinement
{
    private readonly HashSet<(int,int)> cells = new();
    private readonly int step;

    public Refinement(int step, Cubic[] guides)
    {
        if (step%2 != 0) throw new ArgumentException("Local refinement requires even spacing.");
        this.step = step;
        foreach (var c in guides) Mark(c);
    }

    private void Mark(Cubic c)
    {
        if (c.Radius(c.A) > step*.5)
        {
            var (a,b) = c.Split();
            Mark(a);
            Mark(b);
            return;
        }
        int x = (int)c.A.X/step, y = (int)c.A.Y/step;
        for (int i = x-2; i <= x+2; i++)
        for (int j = y-2; j <= y+2; j++) cells.Add((i,j));
    }

    public bool Contains(Point p) => cells.Contains(((int)p.X/step,(int)p.Y/step));

    public bool Keep(Point p)
    {
        if (p.X%step == 0 && p.Y%step == 0) return true;
        int x = (int)p.X/step, y = (int)p.Y/step;
        return cells.Contains((x,y)) || p.X%step == 0 && cells.Contains((x-1,y))
            || p.Y%step == 0 && cells.Contains((x,y-1));
    }
}
