using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Editing;
using P=CurveWarp.Geometry.Point;

namespace CurveWarp.Desktop;

public sealed class Surface : FrameworkElement
{
    internal Viewport View;
    internal Session? State;
    internal BitmapSource? Original,Preview;
    internal volatile DisplayTransform? Colors;
    internal InspectionFrame? Detail;
    internal bool ShowBaseline;
    internal int Selected=-1,Hovered=-1;
    internal bool Compare,Hidden,Invalid,ShowSources;
    internal bool ShowGrid;
    internal P[]? References;

    private static readonly Brush Checker=CreateChecker();

    private static Brush CreateChecker()
    {
        var drawing=new DrawingGroup();
        using (var context=drawing.Open())
        {
            context.DrawRectangle(Brushes.LightGray,null,new Rect(0,0,24,24));
            context.DrawRectangle(Brushes.DarkGray,null,new Rect(0,0,12,12));
            context.DrawRectangle(Brushes.DarkGray,null,new Rect(12,12,12,12));
        }
        var brush=new DrawingBrush(drawing)
        {
            TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,24,24)
        };
        brush.Freeze();
        return brush;
    }

    private void DrawGrid(DrawingContext dc)
    {
        var map=State!.Map;
        var geometry=new StreamGeometry();
        double pitch=Math.Max(map.Width,map.Height)/16.0;
        using (var context=geometry.Open())
        {
            void Lines(bool vertical,int span,int length)
            {
                int steps=(int)Math.Ceiling(length*12/pitch);
                for (double u=pitch;u<span;u+=pitch)
                {
                    Point At(double t)=>Screen(map.Forward(vertical ? new(u,t) : new(t,u)));
                    context.BeginFigure(At(0),false,false);
                    for (int i=1;i<=steps;i++) context.LineTo(At((double)i*length/steps),true,false);
                }
            }
            Lines(true,map.Width,map.Height);
            Lines(false,map.Height,map.Width);
        }
        dc.PushOpacity(.55);
        dc.DrawGeometry(null,new Pen(Brushes.Black,2.5),geometry);
        dc.DrawGeometry(null,new Pen(Brushes.White,1),geometry);
        dc.Pop();
    }
    internal Trace? Draft;
    internal P? First;
    internal (P Start,P End)? Guide;
    internal Point Screen(P p)
    {
        var q=View.Screen(p);
        return new(q.X,q.Y);
    }

    internal Rect AnchorBounds(P pos)
    {
        var q=Screen(pos);
        return new Rect(q.X-4.5,q.Y-4.5,9,9);
    }

    private StreamGeometry Segment(CurveWarp.Geometry.Cubic c)
    {
        var shape=new StreamGeometry();
        using var ctx=shape.Open();
        ctx.BeginFigure(Screen(c.A),false,false);
        ctx.BezierTo(Screen(c.B),Screen(c.C),Screen(c.D),true,false);
        return shape;
    }

    internal bool HitsStroke(Trace trace,P screen)
    {
        // Hover runs on every pointer move. Skip WPF geometry for cubics whose
        // control bounds cannot reach the six-DIP hit area.
        const double radius=6;
        var p=View.Image(screen);
        double margin=radius/View.Scale;
        double left=p.X-margin,right=p.X+margin,top=p.Y-margin,bottom=p.Y+margin;
        foreach (var c in trace.Parts)
        {
            if (c.A.X<left && c.B.X<left && c.C.X<left && c.D.X<left ||
                c.A.X>right && c.B.X>right && c.C.X>right && c.D.X>right ||
                c.A.Y<top && c.B.Y<top && c.C.Y<top && c.D.Y<top ||
                c.A.Y>bottom && c.B.Y>bottom && c.C.Y>bottom && c.D.Y>bottom) continue;
            if (Segment(c).StrokeContains(new Pen(Brushes.Black,2*radius),new Point(screen.X,screen.Y)))
                return true;
        }
        return false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(21,22,24)),null,new Rect(RenderSize));
        if (State==null)
        {
            var text=new FormattedText("Open a photograph   ·   Ctrl+O",System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,new Typeface("Segoe UI"),17,Brushes.Silver,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text,new((ActualWidth-text.Width)/2,(ActualHeight-text.Height)/2));
            return;
        }
        var p=State.Photo;
        if (p.HasAlpha) dc.DrawRectangle(Checker,null,new Rect(Screen(default),Screen(new(p.Width,p.Height))));
        if (Detail is { } detail)
        {
            var rect=detail.Bounds;
            dc.DrawImage(Compare ? detail.Original : ShowBaseline ? detail.Baseline : detail.Corrected,
                new Rect(Screen(new(rect.X,rect.Y)),Screen(new(rect.X+rect.Width,rect.Y+rect.Height))));
        }
        else
        {
            var raw=(Compare?Original:Preview)!;
            dc.DrawImage(Colors?.Preview(raw) ?? raw,new Rect(Screen(default),Screen(new(p.Width,p.Height))));
        }
        if (Hidden || Compare) return;
        if (ShowGrid) DrawGrid(dc);
        var outline=new Pen(Brushes.Black,3.5);
        void Path(Trace trace,Brush brush,bool selected,bool hovered=false)
        {
            var line=new Pen(brush,hovered ? 2.5 : 1.7);
            var edge=hovered ? new Pen(Brushes.Black,7.5) : outline;
            var highlight=hovered ? new Pen(Brushes.White,5.5) : null;
            foreach (var c in trace.Parts)
            {
                var shape=Segment(c);
                dc.DrawGeometry(null,edge,shape);
                if (highlight!=null) dc.DrawGeometry(null,highlight,shape);
                dc.DrawGeometry(null,line,shape);
            }
            if (!selected) return;
            foreach (var c in trace.Parts)
            foreach (var (a,b) in new[]{(c.A,c.B),(c.D,c.C)})
            {
                dc.DrawLine(new Pen(Brushes.Black,2.5),Screen(a),Screen(b));
                dc.DrawLine(new Pen(brush,1),Screen(a),Screen(b));
                dc.DrawEllipse(brush,new Pen(Brushes.Black,1.5),Screen(b),4,4);
            }
            foreach (var (id,pos) in trace.Controls())
                if (id.Slot is 0 or 3) Anchor(pos,brush);
        }
        void Anchor(P pos,Brush brush)
        {
            dc.DrawRectangle(brush,new Pen(Brushes.Black,1.5),AnchorBounds(pos));
        }
        for (int i=0;i<State.Features.Length;i++)
        {
            var feature=State.Features[i];
            if (!feature.Visible) continue;
            if (ShowSources && !feature.Unbound)
            {
                var pen=new Pen(Brushes.White,1.5){DashStyle=DashStyles.Dash};
                foreach (var c in feature.SourcePath.Parts)
                {
                    var shape=Segment(c);
                    dc.DrawGeometry(null,new Pen(Brushes.Black,3){DashStyle=new DashStyle([1,.5],0)},shape);
                    dc.DrawGeometry(null,pen,shape);
                }
            }
            if (i==Selected && Draft!=null) continue;
            Path(feature.Path,feature.Unbound?Brushes.Cyan:feature.Protected?Brushes.SpringGreen:i==Selected?Brushes.Gold:Brushes.DeepSkyBlue,
                i==Selected && !feature.Protected && References==null,i==Hovered);
        }
        if (Guide is { } guide)
        {
            var a=Screen(guide.Start);
            var b=Screen(guide.End);
            dc.DrawLine(new Pen(Brushes.Black,3),a,b);
            dc.DrawLine(new Pen(Brushes.Cyan,1.7){DashStyle=DashStyles.Dash},a,b);
        }
        if (Draft!=null) Path(Draft,Invalid?Brushes.OrangeRed:Selected<0 || State.Features[Selected].Unbound?Brushes.Cyan:Brushes.Gold,true);
        else if (First is P start) Anchor(start,Brushes.Cyan);
        if (References is { } refs)
        {
            var a=Screen(refs[0]);
            var b=Screen(refs[1]);
            dc.DrawLine(new Pen(Brushes.Black,3),a,b);
            dc.DrawLine(new Pen(Brushes.Cyan,1.5){DashStyle=DashStyles.Dash},a,b);
            foreach (var q in new[]{a,b})
                dc.DrawEllipse(Brushes.Cyan,new Pen(Brushes.Black,2),q,7,7);
        }
    }
}
