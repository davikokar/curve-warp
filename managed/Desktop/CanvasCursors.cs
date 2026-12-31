using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CurveWarp.Desktop;

internal static class CanvasCursors
{
    public static Cursor OpenHand { get; }=Create(16,17,DrawHand);
    public static Cursor Finish { get; }=Create(10,10,DrawFinish);
    public static Cursor Locked { get; }=Create(2,2,DrawLocked);
    public static Cursor MoveAnchor { get; }=Create(16,16,dc=>DrawMove(dc,true));
    public static Cursor MoveHandle { get; }=Create(16,16,dc=>DrawMove(dc,false));

    private static void DrawLocked(DrawingContext dc)
    {
        var arrow=System.Windows.Media.Geometry.Parse("M2,2 V23 L7,18 L11,27 L15,25 L11,16 H19 Z");
        var edge=new Pen(Brushes.Black,1.5){LineJoin=PenLineJoin.Round};
        dc.DrawGeometry(Brushes.White,edge,arrow);
        var shackle=System.Windows.Media.Geometry.Parse("M20,21 V17 A4,4 0 0 1 28,17 V21");
        dc.DrawGeometry(null,new Pen(Brushes.Black,4),shackle);
        dc.DrawGeometry(null,new Pen(Brushes.White,2),shackle);
        dc.DrawRoundedRectangle(Brushes.White,edge,new(17.5,19.5,13,11),2,2);
        dc.DrawEllipse(Brushes.Black,null,new(24,24),1.75,1.75);
        dc.DrawLine(new Pen(Brushes.Black,2),new(24,24),new(24,28));
    }

    private static void DrawMove(DrawingContext dc,bool anchor)
    {
        // The hollow center matches the control and keeps its position visible.
        var arrows=System.Windows.Media.Geometry.Parse(
            "M16,9 V2 M12,6 L16,2 L20,6 M16,23 V30 M12,26 L16,30 L20,26 "+
            "M9,16 H2 M6,12 L2,16 L6,20 M23,16 H30 M26,12 L30,16 L26,20");
        void Outline(Pen pen)
        {
            dc.DrawGeometry(null,pen,arrows);
            if (anchor) dc.DrawRectangle(null,pen,new(11.5,11.5,9,9));
            else dc.DrawEllipse(null,pen,new(16,16),4.5,4.5);
        }
        Outline(new Pen(Brushes.Black,3.5){LineJoin=PenLineJoin.Round});
        Outline(new Pen(Brushes.White,1.5){LineJoin=PenLineJoin.Round});
    }

    private static void DrawFinish(DrawingContext dc)
    {
        // Keep the anchor visible through the center of the crosshair.
        var cross=System.Windows.Media.Geometry.Parse("M1,10 H7 M13,10 H19 M10,1 V7 M10,13 V19");
        dc.DrawGeometry(null,new Pen(Brushes.Black,3),cross);
        dc.DrawGeometry(null,new Pen(Brushes.White,1.5),cross);
        dc.DrawEllipse(Brushes.DarkGreen,new Pen(Brushes.White,1.5),new(23,23),8,8);
        var check=System.Windows.Media.Geometry.Parse("M18.5,23 L22,26.5 L27.5,19.5");
        dc.DrawGeometry(null,new Pen(Brushes.White,2.5){LineJoin=PenLineJoin.Round},check);
    }

    // Windows' standard hand points with one finger. Draw an open palm instead.
    private static void DrawHand(DrawingContext dc)
    {
        var hand=System.Windows.Media.Geometry.Parse(
            "M 12,29 Q 11,26 8,23 L 2,16 C 0,13 3,11 5,13 L 10,17 " +
            "L 6,7 C 5,4 9,3 10,6 L 13,13 L 12,4 C 12,1 16,1 16,4 L 17,12 " +
            "L 18,4 C 18,1 22,2 22,5 L 21,13 L 25,7 C 27,5 30,7 28,10 " +
            "L 26,17 Q 26,23 22,27 L 22,29 Z");
        dc.DrawGeometry(Brushes.White,new Pen(Brushes.Black,1.5){LineJoin=PenLineJoin.Round},hand);
    }

    private static Cursor Create(byte x,byte y,Action<DrawingContext> draw)
    {
        var visual=new DrawingVisual();
        using (var dc=visual.RenderOpen()) draw(dc);
        var bitmap=new RenderTargetBitmap(32,32,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var png=new MemoryStream();
        encoder.Save(png);
        // Single-image CUR directory with the pointer hotspot in bitmap pixels.
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        writer.Write(new byte[]{0,0,2,0,1,0,32,32,0,0,x,0,y,0});
        writer.Write((int)png.Length);
        writer.Write(22);
        png.WriteTo(stream);
        stream.Position=0;
        return new Cursor(stream,true);
    }
}
