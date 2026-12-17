using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CurveWarp.Desktop;

internal static class PanCursor
{
    // Windows' standard hand points with one finger. Draw an open palm instead.
    public static Cursor OpenHand { get; }=Create();

    private static Cursor Create()
    {
        var hand=System.Windows.Media.Geometry.Parse(
            "M 12,29 Q 11,26 8,23 L 2,16 C 0,13 3,11 5,13 L 10,17 " +
            "L 6,7 C 5,4 9,3 10,6 L 13,13 L 12,4 C 12,1 16,1 16,4 L 17,12 " +
            "L 18,4 C 18,1 22,2 22,5 L 21,13 L 25,7 C 27,5 30,7 28,10 " +
            "L 26,17 Q 26,23 22,27 L 22,29 Z");
        var visual=new DrawingVisual();
        using (var dc=visual.RenderOpen())
            dc.DrawGeometry(Brushes.White,new Pen(Brushes.Black,1.5){LineJoin=PenLineJoin.Round},hand);
        var bitmap=new RenderTargetBitmap(32,32,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var png=new MemoryStream();
        encoder.Save(png);
        // Single-image CUR directory, hotspot centered on the palm.
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        writer.Write(new byte[]{0,0,2,0,1,0,32,32,0,0,16,0,17,0});
        writer.Write((int)png.Length);
        writer.Write(22);
        png.WriteTo(stream);
        stream.Position=0;
        return new Cursor(stream,true);
    }
}
