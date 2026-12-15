using System.Collections.Immutable;
using CurveWarp.Geometry;

namespace CurveWarp.Editing;

public readonly record struct Control(int Segment,int Slot);
public sealed record Trace(ImmutableArray<Cubic> Parts)
{
    public IEnumerable<(Control Id,Point Position)> Controls()
    {
        for (int i=0; i<Parts.Length; i++)
        {
            var c=Parts[i];
            if (i==0) yield return (new(i,0),c.A);
            yield return (new(i,1),c.B);
            yield return (new(i,2),c.C);
            yield return (new(i,3),c.D);
        }
    }

    // Match the change in displacement per unit of starting arc length
    // on both sides of a join. Aligned arms stay aligned even at unequal lengths.
    public Trace MoveLinked(Control id,Point delta)
    {
        int i=id.Segment;
        if (id.Slot==1 && i>0)
            return Pair(Parts[i].A,Parts[i].B,Parts[i-1].C,new(i-1,2));
        if (id.Slot==2 && i+1<Parts.Length)
            return Pair(Parts[i].D,Parts[i].C,Parts[i+1].B,new(i+1,1));
        return Move(id,delta);

        Trace Pair(Point anchor,Point handle,Point opposite,Control other)
        {
            double length=(handle-anchor).Length;
            var moved=Move(id,delta);
            if (length<1e-6) return moved;
            return moved.Move(other,delta*(-(opposite-anchor).Length/length));
        }
    }

    public Trace Move(Control id,Point delta,bool symmetric=false)
    {
        int i=id.Segment;
        var c=Parts[i];
        var parts=Parts.ToBuilder();
        switch (id.Slot)
        {
            case 0: parts[i]=c with { A=c.A+delta,B=c.B+delta }; break;
            case 1:
                parts[i]=c with { B=c.B+delta };
                if (symmetric && i>0) parts[i-1]=parts[i-1] with { C=c.A*2-parts[i].B };
                break;
            case 2:
                parts[i]=c with { C=c.C+delta };
                if (symmetric && i+1<parts.Count) parts[i+1]=parts[i+1] with { B=c.D*2-parts[i].C };
                break;
            case 3:
                parts[i]=c with { D=c.D+delta,C=c.C+delta };
                if (i+1<parts.Count)
                {
                    var next=parts[i+1];
                    parts[i+1]=next with { A=next.A+delta,B=next.B+delta };
                }
                break;
            default: throw new ArgumentOutOfRangeException(nameof(id));
        }
        return new(parts.ToImmutable());
    }

    public Trace Transform(Func<Point,Point> f) =>
        new([..Parts.Select(c=>new Cubic(f(c.A),f(c.B),f(c.C),f(c.D)))]);

    // Integrate line-segment moments on an adaptive arc-length approximation.
    public Trace Straighten(Direction direction)
    {
        double length=0,xx=0,xy=0,yy=0;
        Point sum=default;
        void Measure(Cubic c,int depth)
        {
            double l=(c.D-c.A).Length;
            if (depth<18 && (c.B-c.A).Length+(c.C-c.B).Length+(c.D-c.C).Length-l>1e-6)
            {
                var (a,b)=c.Split();
                Measure(a,depth+1);
                Measure(b,depth+1);
                return;
            }
            Point m=(c.A+c.D)*.5,d=c.D-c.A;
            sum+=m*l;
            length+=l;
            xx+=l*(m.X*m.X+d.X*d.X/12);
            xy+=l*(m.X*m.Y+d.X*d.Y/12);
            yy+=l*(m.Y*m.Y+d.Y*d.Y/12);
        }
        foreach (var part in Parts) Measure(part,0);
        if (!(length>1e-8)) throw new ArgumentException("Draw a longer feature.");
        Point center=sum*(1/length);
        xx=xx/length-center.X*center.X;
        xy=xy/length-center.X*center.Y;
        yy=yy/length-center.Y*center.Y;
        if (direction==Direction.BestFit && double.Hypot(xx-yy,2*xy)<1e-9*(xx+yy))
            throw new ArgumentException("Choose horizontal or vertical for this shape.");
        double angle=.5*Math.Atan2(2*xy,xx-yy);
        Point axis=direction switch
        {
            Direction.Horizontal=>new(1,0),
            Direction.Vertical=>new(0,1),
            _=>new(Math.Cos(angle),Math.Sin(angle))
        };
        double Dot(Point p)=>p.X*axis.X+p.Y*axis.Y;
        double sign=Math.Sign(Dot(Parts[^1].D-Parts[0].A));
        foreach (var c in Parts)
        {
            double a=sign*Dot(c.B-c.A), b=sign*Dot(c.C-c.B), d=sign*Dot(c.D-c.C);
            // Quadratic derivative in Bernstein form must stay nonnegative.
            if (!(a+b+d>1e-8) || a<0 || d<0 || b < -Math.Sqrt(a*d))
                throw new ArgumentException("Projection reverses or collapses the trace. Choose another direction.");
        }
        return Transform(p=>center+axis*Dot(p-center));
    }
}

public enum Direction { BestFit, Horizontal, Vertical }
