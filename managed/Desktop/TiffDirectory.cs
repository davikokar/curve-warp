using System.Buffers.Binary;
using System.IO;

namespace CurveWarp.Desktop;

// WIC exposes a decoded composite even for some layered documents. Inspect the
// original classic TIFF directory before allowing the codec to supply pixels.
internal sealed class TiffDirectory
{
    private readonly byte[] data;
    private readonly bool little;
    private readonly Dictionary<int,int> fields=new();
    private const string Invalid="Invalid or incomplete TIFF directory or pixel data.";
    private const string Flatten="Choose a flattened, single-image RGB16 or straight RGBA8/16 TIFF without layers or masks.";

    public static bool IsTiff(ReadOnlySpan<byte> data) => data.StartsWith("II"u8) || data.StartsWith("MM"u8);

    private ReadOnlySpan<byte> Range(long offset,long size)
    {
        if (offset<0 || size<0 || size>data.Length-offset) throw new IOException(Invalid);
        return data.AsSpan((int)offset,(int)size);
    }

    private ushort Short(long offset) => little ? BinaryPrimitives.ReadUInt16LittleEndian(Range(offset,2))
        : BinaryPrimitives.ReadUInt16BigEndian(Range(offset,2));
    private uint Long(long offset) => little ? BinaryPrimitives.ReadUInt32LittleEndian(Range(offset,4))
        : BinaryPrimitives.ReadUInt32BigEndian(Range(offset,4));

    private long Number(int tag,long fallback=-1,long count=1,long index=0)
    {
        if (!fields.TryGetValue(tag,out int entry)) return fallback;
        int size=Short(entry+2) switch { 3=>2, 4=>4, _=>throw new IOException(Invalid) };
        if (Long(entry+4)!=count) throw new IOException(Invalid);
        long start=count*size<=4 ? entry+8 : (long)Long(entry+8);
        return size==2 ? Short(start+index*2) : Long(start+index*4);
    }

    public ReadOnlySpan<byte> Profile
    {
        get
        {
            if (!fields.TryGetValue(34675,out int entry)) return default;
            uint length=Long(entry+4);
            if (Short(entry+2)!=7 || length<132) throw new IOException("Invalid TIFF ICC profile.");
            return Range(Long(entry+8),length);
        }
    }

    public bool HasAlpha { get; }
    public bool High { get; }

    public TiffDirectory(byte[] bytes)
    {
        data=bytes;
        little=data.AsSpan().StartsWith("II"u8);
        if (!IsTiff(data) || Short(2)!=42) throw new NotSupportedException("Choose a classic TIFF. BigTIFF is unsupported.");
        long first=Long(4);
        int n=Short(first);
        if (first<8 || n==0) throw new IOException(Invalid);
        if (Long(first+2+12L*n)!=0) throw new NotSupportedException(Flatten);
        for (int i=0;i<n;i++)
        {
            int entry=(int)first+2+12*i;
            int tag=Short(entry);
            if (!fields.TryAdd(tag,entry)) throw new IOException(Invalid);
            // SubIFDs and Photoshop ImageSourceData (layers and masks).
            if (tag is 330 or 37724) throw new NotSupportedException(Flatten);
        }
        if (Number(254,0)!=0 || Number(262)!=2 || Number(284,1)!=1)
            throw new NotSupportedException(Flatten);
        long channels=Number(277);
        HasAlpha=channels==4 && Number(338)==2; // Explicit unassociated alpha only.
        if (!HasAlpha && (channels!=3 || fields.ContainsKey(338)))
            throw new NotSupportedException("TIFF transparency requires one straight (unassociated) alpha channel.");
        long depth=Number(258,-1,channels);
        High=depth==16;
        if (!High && !(HasAlpha && depth==8)) throw new NotSupportedException(Flatten);
        for (int c=0;c<channels;c++)
            if (Number(258,-1,channels,c)!=depth || Number(339,1,channels,c)!=1)
                throw new NotSupportedException("TIFF requires uniform unsigned channel depth.");
        if (Number(274,1)!=1) throw new NotSupportedException("TIFF requires normal top-left orientation.");
        long compression=Number(259,1),predictor=Number(317,1);
        if (compression is not (1 or 5 or 8 or 32946) || predictor is not (1 or 2) ||
            (compression==1 && predictor!=1) || Number(266,1)!=1)
            throw new NotSupportedException("Use uncompressed, LZW or ZIP TIFF.");
        CheckBlocks(Number(256),Number(257),compression==1,channels*depth/8);
    }

    private void CheckBlocks(long width,long height,bool raw,long pixelBytes)
    {
        if (width<=0 || height<=0 || width>Array.MaxLength/pixelBytes/height) throw new IOException(Invalid);
        bool tiled=fields.ContainsKey(324);
        if (tiled && (fields.ContainsKey(273) || fields.ContainsKey(279)) ||
            !tiled && (fields.ContainsKey(322) || fields.ContainsKey(323) || fields.ContainsKey(325)))
            throw new IOException(Invalid);
        long w=tiled ? Number(322) : width;
        long h=tiled ? Number(323) : Math.Min(height,Number(278,height));
        if (w<=0 || h<=0 || w>Array.MaxLength/pixelBytes/h) throw new IOException(Invalid);
        long count=((width+w-1)/w)*((height+h-1)/h);
        if (count>data.Length/4) throw new IOException(Invalid);
        for (long i=0;i<count;i++)
        {
            long offset=Number(tiled ? 324 : 273,-1,count,i);
            long size=Number(tiled ? 325 : 279,-1,count,i);
            long rows=tiled ? h : Math.Min(h,height-i*h);
            if (offset<8 || size<=0 || (raw && size!=w*rows*pixelBytes)) throw new IOException(Invalid);
            Range(offset,size);
        }
    }
}
