using System.Collections.Immutable;
using CurveWarp.Geometry;

namespace CurveWarp.Editing;

public readonly record struct Control(int Segment,int Slot);
public enum Tangent { Auto, Corner, Smooth, Symmetric }
public sealed record Trace(ImmutableArray<Cubic> Parts)
{
    // Unit intervals index the cubics at binding. Edited knots may span
    // several original intervals, or partition one at arbitrary parameters.
    public ImmutableArray<double> Knots { get; init; }=[];
    public ImmutableArray<Tangent> Modes { get; init; }=[];
    public double Knot(int i) => Knots.IsEmpty ? i : Knots[i];
    public Tangent Mode(int i) => Modes.IsEmpty ? Tangent.Auto : Modes[i];
    public (int Part,double T) Nearest(Point point)
    {
        double best=double.PositiveInfinity,t=0;
        int part=0;
        for (int i=0;i<Parts.Length;i++)
        {
            double Distance(double u)=>(Parts[i].At(u)-point).Length;
            double previous=Distance(0),current=Distance(1.0/64);
            for (int j=1;j<=64;j++)
            {
                double next=j==64 ? double.PositiveInfinity : Distance((j+1)/64.0);
                if (current<=next && (current<=previous || j==1))
                {
                    double a=(j-1)/64.0,b=Math.Min(1,(j+1)/64.0);
                    for (int k=0;k<40;k++)
                    {
                        double step=(b-a)/3;
                        if (Distance(a+step)<Distance(b-step)) b-=step;
                        else a+=step;
                    }
                    double u=(a+b)/2,d=Distance(u);
                    if (d<best) (best,part,t)=(d,i,u);
                }
                previous=current;
                current=next;
            }
        }
        return (part,t);
    }
    private ImmutableArray<Tangent> Types => Modes.IsEmpty
        ? [..Enumerable.Repeat(Tangent.Auto,Parts.Length+1)] : Modes;

    // Unbound only. Binding establishes fresh correspondence for the whole trace.
    public Trace Extend(Point point,bool atStart)
    {
        var parts=atStart ? Parts.Insert(0,Cubic.Line(point,Parts[0].A))
                          : Parts.Add(Cubic.Line(Parts[^1].D,point));
        if (Modes.IsEmpty) return new Trace(parts);
        var modes=Modes.SetItem(atStart ? 0 : Parts.Length,Tangent.Auto);
        return new Trace(parts) { Modes=atStart ? modes.Insert(0,Tangent.Auto) : modes.Add(Tangent.Auto) };
    }

    public Trace Insert(int part,double t)
    {
        var (a,b)=Parts[part].Split(t);
        double u=Knot(part)+(Knot(part+1)-Knot(part))*t;
        if (Math.Min(u-Knot(part),Knot(part+1)-u)<1e-8)
            throw new ArgumentException("Choose a point farther from the anchor.");
        var knots=Enumerable.Range(0,Parts.Length+1).Select(Knot).ToImmutableArray();
        return this with { Parts=Parts.SetItem(part,a).Insert(part+1,b),
            Knots=knots.Insert(part+1,u),Modes=Types.Insert(part+1,Tangent.Smooth) };
    }

    public Trace Remove(int join)
    {
        if (Parts.Length<2) throw new ArgumentException("Keep at least two anchors.");
        if (join==0 || join==Parts.Length)
            return this with { Parts=Parts.RemoveAt(join==0 ? 0 : join-1),Modes=Types.RemoveAt(join),Knots=[] };
        var a=Parts[join-1];
        var b=Parts[join];
        var knots=Enumerable.Range(0,Parts.Length+1).Select(Knot).ToImmutableArray();
        double split=(knots[join]-knots[join-1])/(knots[join+1]-knots[join-1]);
        // Least squares at equal parameter intervals, endpoints fixed.
        double xx=0,xy=0,yy=0;
        Point x=default,y=default;
        for (int k=1;k<64;k++)
        {
            double t=k/64.0,s=1-t,u=3*s*s*t,v=3*s*t*t;
            var p=(t<=split?a.At(t/split):b.At((t-split)/(1-split)))-a.A*(s*s*s)-b.D*(t*t*t);
            xx+=u*u; xy+=u*v; yy+=v*v; x+=p*u; y+=p*v;
        }
        double scale=1/(xx*yy-xy*xy);
        var merged=new Cubic(a.A,(x*yy-y*xy)*scale,(y*xx-x*xy)*scale,b.D);
        return this with { Parts=Parts.RemoveAt(join).SetItem(join-1,merged),
            Modes=Types.RemoveAt(join),Knots=knots.RemoveAt(join) };
    }

    public Trace ConvertJoin(int join,Tangent mode)
    {
        if (join<=0 || join>=Parts.Length) throw new ArgumentException("Choose an interior anchor.");
        var next=this with { Modes=Types.SetItem(join,mode) };
        if (mode is Tangent.Auto or Tangent.Corner) return next;
        var right=Parts[join];
        var left=Parts[join-1];
        var arm=right.B-right.A;
        var opposite=left.C-left.D;
        if (arm.Length<1e-8) arm=default(Point)-opposite;
        if (arm.Length<1e-8) throw new ArgumentException("Extend a handle before aligning this anchor.");
        double length=mode==Tangent.Symmetric ? arm.Length : opposite.Length;
        return next with { Parts=Parts.SetItem(join-1,left with { C=left.D-arm*(length/arm.Length) })
            .SetItem(join,right with { B=right.A+arm }) };
    }

    public Trace DragControl(Control id,Point delta,bool bound,bool independent,bool mirror)
    {
        int join=id.Slot==1 ? id.Segment : id.Segment+1;
        if (id.Slot is not (1 or 2) || join==0 || join==Parts.Length) return Move(id,delta);
        if (mirror) return Move(id,delta,true);
        if (independent) return Move(id,delta);
        return Mode(join) switch
        {
            Tangent.Symmetric=>Move(id,delta,true),
            Tangent.Smooth=>Move(id,delta).AlignOpposite(id),
            Tangent.Auto when bound=>MoveLinked(id,delta),
            _=>Move(id,delta)
        };
    }

    private Trace AlignOpposite(Control id)
    {
        int i=id.Segment;
        var c=Parts[i];
        bool right=id.Slot==1;
        var arm=right ? c.B-c.A : c.C-c.D;
        var other=right ? Parts[i-1].C-c.A : Parts[i+1].B-c.D;
        if (arm.Length<1e-8) return this;
        return Move(right?new(i-1,2):new(i+1,1),arm*(-other.Length/arm.Length)-other);
    }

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
        return this with { Parts=parts.ToImmutable() };
    }

    public Trace Transform(Func<Point,Point> f) =>
        this with { Parts=[..Parts.Select(c=>new Cubic(f(c.A),f(c.B),f(c.C),f(c.D)))] };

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
        return Project(center,axis);
    }

    public Trace Through(Point first,Point second)
    {
        var line=second-first;
        if (!(line.Length>1e-6) || !double.IsFinite(line.Length))
            throw new ArgumentException("Choose two distinct reference positions.");
        return Project(first,line*(1/line.Length));
    }

    private Trace Project(Point center,Point axis)
    {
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
