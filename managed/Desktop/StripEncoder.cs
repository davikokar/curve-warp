using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using CurveWarp.Editing;

namespace CurveWarp.Desktop;

// Only the standalone editor's straight, interleaved RGB(A) layouts.
// Each call owns a disposable strip. Conversion must never touch the source.
internal abstract class StripEncoder : IDisposable
{
    public abstract void Write(Span<byte> bytes,CancellationToken token);
    public virtual void Dispose() {}

    protected static void SwapRedBlue(Span<byte> bytes)
    {
        for (int i=0;i<bytes.Length;i+=4) (bytes[i],bytes[i+2])=(bytes[i+2],bytes[i]);
    }
}

// Classic little-endian TIFF. Store the small directory and strip tables
// before the pixels so neither seeking nor a full image buffer is needed.
internal sealed class TiffStrips : StripEncoder
{
    private readonly Stream output;
    private readonly bool bgra;

    public TiffStrips(Stream output,Photo photo,int rows,(double X,double Y) dpi,byte[]? profile)
    {
        this.output=output;
        bgra=photo.HasAlpha && photo.Depth==8;
        int channels=photo.Channels;
        int stride=checked(photo.Width*channels*(photo.Depth/8));
        int count=(photo.Height-1)/rows+1;
        int tags=13+(photo.HasAlpha ? 1 : 0)+(profile==null ? 0 : 1);
        int bits=8+2+12*tags+4;
        int resolution=bits+channels*2;
        int offsets=resolution+16;
        int sizes=checked(offsets+4*count);
        int icc=checked(sizes+4*count);
        int pixels=checked(icc+((profile?.Length ?? 0)+1)/2*2);
        int Size(int i)=>checked(Math.Min(rows,photo.Height-i*rows)*stride);
        using var writer=new BinaryWriter(output,System.Text.Encoding.UTF8,true);
        void Tag(ushort id,ushort type,int n,int value)
        {
            writer.Write(id); writer.Write(type); writer.Write(n); writer.Write(value);
        }
        writer.Write("II"u8);
        writer.Write((ushort)42);
        writer.Write(8);
        writer.Write((ushort)tags);
        Tag(256,4,1,photo.Width);
        Tag(257,4,1,photo.Height);
        Tag(258,3,channels,bits);
        Tag(259,3,1,1);
        Tag(262,3,1,2);
        Tag(273,4,count,count==1 ? pixels : offsets);
        Tag(277,3,1,channels);
        Tag(278,4,1,rows);
        Tag(279,4,count,count==1 ? Size(0) : sizes);
        Tag(282,5,1,resolution);
        Tag(283,5,1,resolution+8);
        Tag(284,3,1,1);
        Tag(296,3,1,2);
        if (photo.HasAlpha) Tag(338,3,1,2);
        if (profile!=null) Tag(34675,7,profile.Length,icc);
        writer.Write(0);
        for (int i=0;i<channels;i++) writer.Write((ushort)photo.Depth);
        foreach (double value in new[]{dpi.X,dpi.Y})
        {
            uint denominator=value<400000 ? 10000u : 1u;
            writer.Write(checked((uint)Math.Round(value*denominator)));
            writer.Write(denominator);
        }
        for (int i=0;i<count;i++) writer.Write(checked((uint)(pixels+(long)i*rows*stride)));
        for (int i=0;i<count;i++) writer.Write(Size(i));
        if (profile!=null) writer.Write(profile);
        if (output.Position<pixels) writer.Write((byte)0);
        if (output.Position!=pixels) throw new IOException("Invalid TIFF header size.");
    }

    public override void Write(Span<byte> bytes,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (bgra) SwapRedBlue(bytes);
        output.Write(bytes);
    }
}

// Non-interlaced truecolor PNG. One continuous zlib stream split into IDAT
// chunks. Sub filtering uses only the current row and resets at each left edge.
internal sealed class PngStrips : StripEncoder
{
    private readonly Stream output;
    private readonly ZLibStream compressor;
    private readonly Photo photo;
    private readonly byte[] row;
    private static readonly uint[] Table=Enumerable.Range(0,256).Select(i=>{
        uint crc=(uint)i;
        for (int j=0;j<8;j++) crc=(crc>>1)^((crc&1)==0 ? 0u : 0xedb88320u);
        return crc;
    }).ToArray();

    public PngStrips(Stream output,Photo photo,byte[]? profile)
    {
        this.output=output;
        this.photo=photo;
        row=new byte[checked(photo.Width*photo.Channels*(photo.Depth/8)+1)];
        row[0]=1;
        output.Write([137,80,78,71,13,10,26,10]);
        Span<byte> header=stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header,photo.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..],photo.Height);
        header[8]=(byte)photo.Depth;
        header[9]=photo.HasAlpha ? (byte)6 : (byte)2;
        Chunk(output,"IHDR"u8,header);
        if (profile!=null)
        {
            using var payload=new MemoryStream();
            payload.Write("ICC\0\0"u8);
            using (var z=new ZLibStream(payload,CompressionLevel.Fastest,true)) z.Write(profile);
            Chunk(output,"iCCP"u8,payload.GetBuffer().AsSpan(0,(int)payload.Length));
        }
        compressor=new ZLibStream(new Chunks(output),CompressionLevel.Fastest);
    }

    private static void Chunk(Stream output,ReadOnlySpan<byte> type,ReadOnlySpan<byte> data)
    {
        Span<byte> word=stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word,data.Length);
        output.Write(word);
        output.Write(type);
        output.Write(data);
        uint crc=uint.MaxValue;
        foreach (byte b in type) crc=Table[(byte)(crc^b)]^(crc>>8);
        foreach (byte b in data) crc=Table[(byte)(crc^b)]^(crc>>8);
        BinaryPrimitives.WriteUInt32BigEndian(word,~crc);
        output.Write(word);
    }

    private sealed class Chunks(Stream output) : Stream
    {
        public override void Write(byte[] buffer,int offset,int count)=>Write(buffer.AsSpan(offset,count));
        public override void Write(ReadOnlySpan<byte> data)=>Chunk(output,"IDAT"u8,data);
        public override bool CanRead=>false;
        public override bool CanWrite=>true;
        public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position { get=>throw new NotSupportedException(); set=>throw new NotSupportedException(); }
        public override void Flush()=>output.Flush();
        public override int Read(byte[] b,int start,int size)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long length)=>throw new NotSupportedException();
    }

    public override void Write(Span<byte> bytes,CancellationToken token)
    {
        int step=photo.Channels*(photo.Depth/8);
        int stride=row.Length-1;
        for (int pos=0;pos<bytes.Length;pos+=stride)
        {
            token.ThrowIfCancellationRequested();
            var line=bytes.Slice(pos,stride);
            if (photo.Depth==16)
            {
                var words=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,ushort>(line);
                BinaryPrimitives.ReverseEndianness(words,words);
            }
            else if (photo.HasAlpha) SwapRedBlue(line);
            line[..step].CopyTo(row.AsSpan(1));
            int i=step;
            for (;i<=stride-Vector<byte>.Count;i+=Vector<byte>.Count)
            {
                var delta=new Vector<byte>(line[i..])-new Vector<byte>(line[(i-step)..]);
                delta.CopyTo(row.AsSpan(i+1));
            }
            for (;i<stride;i++) row[i+1]=(byte)(line[i]-line[i-step]);
            compressor.Write(row);
        }
    }

    public override void Dispose()
    {
        compressor.Dispose();
        Chunk(output,"IEND"u8,[]);
    }
}
