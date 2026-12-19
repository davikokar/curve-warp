using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CurveWarp.Editing;

namespace CurveWarp.Desktop;

// Relative colorimetric, with no black point compensation. Only display copies
// enter this cache. Editing, save and validation always use source-space pixels.
internal sealed class DisplayTransform
{
    private readonly ConditionalWeakTable<BitmapSource,BitmapSource> previews=new();
    private readonly Vector3D[][] channels;
    private readonly byte[][] output;
    internal string SourceName { get; }
    internal string DestinationName { get; }
    internal string? Warning { get; }
    internal string Description => $"{SourceName} → {DestinationName}\nRelative colorimetric · Display only";

    internal static DisplayTransform Create(Photo photo,byte[]? monitor,string? warning=null,byte[]? hostProfile=null)
    {
        var source=RgbProfile.Srgb;
        bool tagged=false;
        if (hostProfile is { Length: >0 })
        {
            source=RgbProfile.Parse(hostProfile);
            tagged=true;
        }
        else if (!photo.EncodedOriginal.IsDefaultOrEmpty)
        {
            var bytes=ImmutableCollectionsMarshal.AsArray(photo.EncodedOriginal)!;
            using var stream=new MemoryStream(bytes,false);
            var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.IgnoreColorProfile |
                BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.None);
            var profiles=PhotoExport.CheckMetadata(decoder,decoder.Frames[0],bytes,display:true);
            if (profiles!=null)
            {
                source=RgbProfile.Parse(PhotoExport.ProfileBytes(profiles[0]));
                tagged=true;
            }
        }
        var destination=RgbProfile.Srgb;
        if (monitor!=null)
        {
            try { destination=RgbProfile.Parse(monitor); }
            catch (Exception e) when (e is InvalidDataException or NotSupportedException)
            {
                warning="Monitor profile unavailable. Using sRGB. "+e.Message;
            }
        }
        return new(source,destination,tagged,warning);
    }

    private DisplayTransform(RgbProfile source,RgbProfile destination,bool tagged,string? warning)
    {
        SourceName=tagged ? source.Name : "Untagged (assumed sRGB)";
        DestinationName=destination.Name;
        Warning=warning;
        var inverse=destination.Matrix;
        inverse.Invert();
        var m=source.Matrix*inverse;
        channels=[Build(source.Curves[0],new(m.M11,m.M12,m.M13)),
                  Build(source.Curves[1],new(m.M21,m.M22,m.M23)),
                  Build(source.Curves[2],new(m.M31,m.M32,m.M33))];
        output=destination.Curves.Select(Encode).ToArray();
    }

    private static Vector3D[] Build(Func<double,double> decode,Vector3D contribution)
    {
        var result=new Vector3D[65536];
        for (int i=0;i<result.Length;i++) result[i]=decode(i/65535d)*contribution;
        return result;
    }

    // Invert each destination curve at half-code boundaries. Quantize only
    // after the source-to-monitor matrix, never before reading a 16-bit sample.
    private static byte[] Encode(Func<double,double> decode)
    {
        var result=new byte[65536];
        int start=0;
        for (int i=0;i<256;i++)
        {
            int end=i==255 ? result.Length : (int)Math.Ceiling(65535*decode((i+.5)/255));
            if (end<start || end>result.Length) throw new InvalidDataException("Invalid monitor tone curve.");
            result.AsSpan(start,end-start).Fill((byte)i);
            start=end;
        }
        return result;
    }

    internal byte[] Convert(Array samples,bool alpha,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        int step=alpha ? 4 : 3;
        bool high=samples is ushort[];
        var bytes=samples as byte[];
        var words=samples as ushort[];
        var result=new byte[samples.Length];
        var red=channels[0]; var green=channels[1]; var blue=channels[2];
        var r=output[0]; var g=output[1]; var b=output[2];
        int swap=alpha ? 2 : 0;
        for (int start=0;start<samples.Length;)
        {
            token.ThrowIfCancellationRequested();
            int end=start+Math.Min(16384*step,samples.Length-start);
            for (int i=start;i<end;i+=step)
            {
                // RGB8 and RGBA16 are red first. BGRA8 is blue first.
                Vector3D v=high ? red[words![i]]+green[words[i+1]]+blue[words[i+2]]
                    : red[bytes![i+swap]*257]+green[bytes[i+1]*257]+blue[bytes[i+2-swap]*257];
                result[i+swap]=r[Index(v.X)];
                result[i+1]=g[Index(v.Y)];
                result[i+2-swap]=b[Index(v.Z)];
                if (alpha) result[i+3]=high ? (byte)((words![i+3]+128)/257) : bytes![i+3];
            }
            start=end;
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Index(double linear) => (int)(Math.Clamp(linear,0,1)*65535+.5);

    internal BitmapSource Preview(BitmapSource raw,CancellationToken token=default) =>
        previews.GetValue(raw,image=>{
            bool alpha=image.Format==PixelFormats.Bgra32;
            int stride=image.PixelWidth*(alpha ? 4 : 3);
            var input=new byte[stride*image.PixelHeight];
            image.CopyPixels(input,stride,0);
            var bitmap=BitmapSource.Create(image.PixelWidth,image.PixelHeight,96,96,image.Format,null,
                Convert(input,alpha,token),stride);
            bitmap.Freeze();
            return bitmap;
        });
}
