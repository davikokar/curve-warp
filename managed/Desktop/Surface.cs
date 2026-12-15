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
    internal int Selected=-1;
    internal bool Compare,Hidden,Invalid,ShowSources;
    internal Trace? Draft;
    internal P? First;
    internal Point Screen(P p)
    {
        var q=View.Screen(p);
        return new(q.X,q.Y);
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
        var pen=new Pen(Brushes.Black,12);
        return trace.Parts.Any(c=>Segment(c).StrokeContains(pen,new Point(screen.X,screen.Y)));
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
        dc.DrawImage(Compare?Original:Preview,new Rect(Screen(default),Screen(new(p.Width,p.Height))));
        if (Hidden || Compare) return;
        var outline=new Pen(Brushes.Black,3.5);
        void Path(Trace trace,Brush brush,bool selected)
        {
            var line=new Pen(brush,1.7);
            foreach (var c in trace.Parts)
            {
                var shape=Segment(c);
                dc.DrawGeometry(null,outline,shape);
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
            var q=Screen(pos);
            dc.DrawRectangle(brush,new Pen(Brushes.Black,1.5),new Rect(q.X-4.5,q.Y-4.5,9,9));
        }
        for (int i=0;i<State.Features.Length;i++)
        {
            var feature=State.Features[i];
            if (!feature.Visible) continue;
            if (ShowSources)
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
            Path(feature.Path,feature.Protected?Brushes.SpringGreen:i==Selected?Brushes.Gold:Brushes.DeepSkyBlue,
                i==Selected && !feature.Protected);
        }
        if (Draft!=null) Path(Draft,Invalid?Brushes.OrangeRed:Selected<0?Brushes.Cyan:Brushes.Gold,true);
        else if (First is P start) Anchor(start,Brushes.Cyan);
    }
}
