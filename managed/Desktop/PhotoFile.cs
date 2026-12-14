using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Editing;

namespace CurveWarp.Desktop;

public static class PhotoFile
{
    public static Photo Load(string path)
    {
        // Own one immutable encoded snapshot even after the file is closed.
        var bytes=File.ReadAllBytes(path);
        using var file=new MemoryStream(bytes,writable:false);
        var decoder=BitmapDecoder.Create(file,BitmapCreateOptions.PreservePixelFormat |
            BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
        var frame=decoder.Frames[0];
        if (decoder.Frames.Count!=1 || (frame.Format!=PixelFormats.Bgr24 &&
            frame.Format!=PixelFormats.Rgb24 && frame.Format!=PixelFormats.Bgr32))
            throw new NotSupportedException("Choose a single opaque RGB8 photograph (JPEG, PNG or BMP).");
        int w=frame.PixelWidth,h=frame.PixelHeight;
        double scale=Math.Min(1,1024.0/Math.Max(w,h));
        BitmapSource source=frame;
        if (scale<1) source=new TransformedBitmap(frame,new ScaleTransform(scale,scale));
        var rgb=new FormatConvertedBitmap(source,PixelFormats.Rgb24,null,0);
        var data=new byte[checked(rgb.PixelWidth*rgb.PixelHeight*3)];
        rgb.CopyPixels(data,rgb.PixelWidth*3,0);
        return new(w,h,rgb.PixelWidth,rgb.PixelHeight,data,ImmutableCollectionsMarshal.AsImmutableArray(bytes));
    }

    public static BitmapSource Bitmap(Photo photo,ReadOnlySpan<byte> pixels)
    {
        var bitmap=BitmapSource.Create(photo.RasterWidth,photo.RasterHeight,96,96,
            PixelFormats.Rgb24,null,pixels.ToArray(),photo.RasterWidth*3);
        bitmap.Freeze();
        return bitmap;
    }
}
