using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Editing;

namespace CurveWarp.Desktop;

public static class PhotoFile
{
    private static readonly string[] Extensions=[".jpg",".jpeg",".png",".bmp",".tif",".tiff"];
    internal static readonly string Filter="RGB photos and transparent PNG or TIFF|"+
        string.Join(";",Extensions.Select(extension=>"*"+extension));

    internal static bool SupportsPath(string path) =>
        Extensions.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);

    public static Photo Load(string path,CancellationToken token=default)
    {
        // Own one immutable encoded snapshot even after the file is closed.
        token.ThrowIfCancellationRequested();
        byte[] bytes;
        using (var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            long size=input.Length;
            if (size>Array.MaxLength || size+32L*1024*1024>PhotoExport.Available())
                throw new IOException("The original file is too large for the available memory.");
            bytes=GC.AllocateUninitializedArray<byte>((int)size);
            for (int pos=0;pos<bytes.Length;)
            {
                token.ThrowIfCancellationRequested();
                int chunk=Math.Min(1024*1024,bytes.Length-pos);
                input.ReadExactly(bytes.AsSpan(pos,chunk));
                pos+=chunk;
            }
        }
        token.ThrowIfCancellationRequested();
        var tiff=TiffDirectory.IsTiff(bytes) ? new TiffDirectory(bytes) : null;
        using var file=new MemoryStream(bytes,writable:false);
        var decoder=BitmapDecoder.Create(file,BitmapCreateOptions.PreservePixelFormat |
            BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
        var frame=decoder.Frames[0];
        var (high,alpha)=ValidateFormat(decoder,bytes);
        if (tiff!=null && (high!=tiff.High || alpha!=tiff.HasAlpha))
            throw new NotSupportedException("Decoded TIFF channels differ from the source.");
        int w=frame.PixelWidth,h=frame.PixelHeight;
        if (high || alpha)
        {
            PhotoExport.CheckMemory(w,h,PhotoExport.Available(),high ? 16 : 8,alpha);
            PhotoExport.CheckMetadata(decoder,frame,bytes,tiff);
        }
        double scale=Math.Min(1,1024.0/Math.Max(w,h));
        if (alpha)
        {
            int rw=Math.Max(1,(int)Math.Round(w*scale)),rh=Math.Max(1,(int)Math.Round(h*scale));
            var preview=AlphaPreview.Create(frame,rw,rh,high,token);
            return new(w,h,rw,rh,preview,ImmutableCollectionsMarshal.AsImmutableArray(bytes),high,true);
        }
        BitmapSource source=frame;
        if (scale<1) source=new TransformedBitmap(frame,new ScaleTransform(scale,scale));
        var rgb=new FormatConvertedBitmap(source,PixelFormats.Rgb24,null,0);
        var data=new byte[checked(rgb.PixelWidth*rgb.PixelHeight*3)];
        rgb.CopyPixels(data,rgb.PixelWidth*3,0);
        return new(w,h,rgb.PixelWidth,rgb.PixelHeight,data,ImmutableCollectionsMarshal.AsImmutableArray(bytes),high);
    }

    internal static (bool High,bool Alpha) ValidateFormat(BitmapDecoder decoder,ReadOnlySpan<byte> bytes)
    {
        if (decoder.Frames.Count!=1) throw new NotSupportedException("Choose a single image.");
        var format=decoder.Frames[0].Format;
        if (decoder is TiffBitmapDecoder)
        {
            if (format==PixelFormats.Rgb48) return (true,false);
            if (format==PixelFormats.Bgra32) return (false,true);
            if (format==PixelFormats.Rgba64) return (true,true);
            throw new NotSupportedException("Choose an RGB16 or straight RGBA8/16 TIFF.");
        }
        if (decoder is PngBitmapDecoder && bytes.Length>=26)
        {
            if (bytes[25]==6 && bytes[24]==8 && format==PixelFormats.Bgra32) return (false,true);
            if (bytes[25]==6 && bytes[24]==16 && format==PixelFormats.Rgba64) return (true,true);
            if (bytes[25]==2 && bytes[24]==16 && format==PixelFormats.Rgb48) return (true,false);
            if (bytes[24]==16 || bytes[25]==6)
                throw new NotSupportedException("Choose an RGB or RGBA PNG with 8 or 16 bits per channel.");
        }
        if (format==PixelFormats.Bgr24 || format==PixelFormats.Rgb24 || format==PixelFormats.Bgr32)
            return (false,false);
        throw new NotSupportedException("Choose an RGB8 JPEG, PNG or BMP, RGB16 PNG or TIFF, or RGBA PNG or TIFF.");
    }

    public static BitmapSource Bitmap(Photo photo,ReadOnlySpan<byte> pixels)
    {
        var bitmap=BitmapSource.Create(photo.RasterWidth,photo.RasterHeight,96,96,
            photo.HasAlpha ? PixelFormats.Bgra32 : PixelFormats.Rgb24,null,pixels.ToArray(),photo.RasterWidth*photo.Channels);
        bitmap.Freeze();
        return bitmap;
    }
}
