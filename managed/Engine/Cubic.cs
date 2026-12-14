namespace CurveWarp.Geometry;

public readonly record struct Cubic(Point A, Point B, Point C, Point D)
{
    public static Cubic Line(Point from, Point to) =>
        new(from, from+(to-from)*(1.0/3), to+(from-to)*(1.0/3), to);

    private static Point Lerp(Point a, Point b, double t) => a*(1-t)+b*t;

    public Point At(double t)
    {
        if (!(t >= 0 && t <= 1)) throw new ArgumentOutOfRangeException(nameof(t));
        var m = Lerp(B,C,t);
        return Lerp(Lerp(Lerp(A,B,t),m,t),Lerp(m,Lerp(C,D,t),t),t);
    }

    public (Cubic Left, Cubic Right) Split(double t = .5)
    {
        if (!(t > 0 && t < 1)) throw new ArgumentOutOfRangeException(nameof(t));
        var b = Lerp(A,B,t);
        var m = Lerp(B,C,t);
        var c = Lerp(C,D,t);
        var u = Lerp(b,m,t);
        var v = Lerp(m,c,t);
        var p = Lerp(u,v,t);
        return (new(A,b,u,p),new(p,v,c,D));
    }

    // Convex hull bound at matching parameters, including tangential error.
    internal double ChordError
    {
        get
        {
            var chord = Line(A,D);
            return Math.Max((B-chord.B).Length,(C-chord.C).Length);
        }
    }

    internal double Radius(Point p) => Math.Max(Math.Max((A-p).Length,(D-p).Length),
        Math.Max((B-p).Length,(C-p).Length));

    public static Cubic operator +(Cubic a, Cubic b) => new(a.A+b.A,a.B+b.B,a.C+b.C,a.D+b.D);
    public static Cubic operator -(Cubic a, Cubic b) => new(a.A-b.A,a.B-b.B,a.C-b.C,a.D-b.D);
}
