using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using CurveWarp.Editing;

namespace CurveWarp.Desktop;

// A single editor session owns the private RGB array. No WIC decoding or file backing.
internal sealed class RgbCapture
{
    internal Photo Photo { get; }
    internal Array Samples { get; }
    internal int ByteCount => Samples.Length*(Photo.Depth/8);
    internal byte[] Pixels => (byte[])Samples; // CW03 byte-only diagnostics

    // CS6 uses unsigned 0..32768. The engine works in full-range RGB48.
    internal static ushort Expand(ushort sample) => sample<=32768
        ? (ushort)((sample*65535u+16384)/32768)
        : throw new InvalidDataException("Invalid Photoshop RGB16 sample.");
    internal static ushort Pack(ushort sample) => (ushort)((sample*32768u+32767)/65535);
    internal byte[] Profile { get; }

    [DllImport("kernel32.dll",SetLastError=true)]
    internal static extern nint MapViewOfFile(SafeFileHandle mapping,uint access,uint high,uint low,nuint bytes);
    [DllImport("kernel32.dll")]
    internal static extern bool UnmapViewOfFile(nint address);

    internal static RgbCapture Read(int width,int height,byte[] header,CancellationToken token,int depth=8,int channels=3)
    {
        if (header.Length!=56 || !Environment.Is64BitProcess) throw new InvalidDataException();
        using var mapping=new SafeFileHandle((nint)BitConverter.ToInt64(header,0),true);
        int stride=BitConverter.ToInt32(header,8),length=BitConverter.ToInt32(header,12);
        int profileSize=BitConverter.ToInt32(header,16);
        if (mapping.IsInvalid || width is <=0 or >300000 || height is <=0 or >300000 ||
            depth is not (8 or 16) || channels is not (3 or 4) || stride!=width*channels*(depth/8) || length!=(long)stride*height || length>512*1024*1024 ||
            profileSize is <0 or >16*1024*1024 || BitConverter.ToUInt32(header,20)!=0)
            throw new InvalidDataException("Invalid RGB capture layout.");
        token.ThrowIfCancellationRequested();
        if ((long)length+profileSize+96*1024*1024>PhotoExport.Available())
            throw new IOException("Insufficient memory for RGB inspection.");
        var address=MapViewOfFile(mapping,4,0,0,(nuint)(length+profileSize)); // FILE_MAP_READ
        if (address==0) throw new IOException("Cannot open the RGB capture.");
        Array samples;
        byte[] profile;
        try
        {
            samples=depth==16 ? GC.AllocateUninitializedArray<ushort>(length/2)
                              : GC.AllocateUninitializedArray<byte>(length);
            var pixels=depth==16 ? new byte[Math.Min(length,1024*1024)] : (byte[])samples;
            profile=new byte[profileSize];
            using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (int i=0;i<length;i+=1024*1024)
            {
                token.ThrowIfCancellationRequested();
                int n=Math.Min(length-i,1024*1024);
                int offset=depth==16 ? 0 : i;
                Marshal.Copy(address+i,pixels,offset,n);
                digest.AppendData(pixels,offset,n);
                if (samples is ushort[] words)
                {
                    var raw=MemoryMarshal.Cast<byte,ushort>(pixels.AsSpan(0,n));
                    for (int j=0;j<raw.Length;j++) words[i/2+j]=Expand(raw[j]);
                }
            }
            if (profileSize!=0) Marshal.Copy(address+length,profile,0,profileSize);
            digest.AppendData(profile);
            if (!digest.GetHashAndReset().AsSpan().SequenceEqual(header.AsSpan(24)))
                throw new InvalidDataException("RGB capture integrity check failed.");
        }
        finally { UnmapViewOfFile(address); }
        mapping.Dispose();
        // Hash the original wire order first. WPF and Desktop use BGRA8 and RGBA16.
        if (channels==4 && samples is byte[] rgba) SwapRedBlue(rgba);
        return new(width,height,samples,profile,token,channels==4);
    }

    internal static void SwapRedBlue(Span<byte> pixels)
    {
        for (int i=0;i<pixels.Length;i+=4)
            (pixels[i],pixels[i+2])=(pixels[i+2],pixels[i]);
    }

    internal void WriteDiagnostic(byte[] target,byte mode,CancellationToken token)
    {
        using var mapping=new SafeFileHandle((nint)BitConverter.ToInt64(target,16),true);
        var address=MapViewOfFile(mapping,2,0,0,(nuint)Pixels.Length); // FILE_MAP_WRITE
        if (address==0) throw new IOException("Cannot open the diagnostic output.");
        try
        {
            var block=new byte[Math.Min(Pixels.Length,1024*1024)];
            for (int i=0;i<Pixels.Length;i+=block.Length)
            {
                token.ThrowIfCancellationRequested();
                int n=Math.Min(block.Length,Pixels.Length-i);
                if (mode==1) Marshal.Copy(Pixels,i,address+i,n);
                else
                {
                    for (int j=0;j<n;j++) block[j]=(byte)(255-Pixels[i+j]);
                    Marshal.Copy(block,0,address+i,n);
                }
            }
        }
        finally { UnmapViewOfFile(address); }
    }

    private RgbCapture(int width,int height,Array pixels,byte[] profile,CancellationToken token,bool alpha)
    {
        Samples=pixels;
        Profile=profile;
        double scale=Math.Min(1,1024.0/Math.Max(width,height));
        int w=Math.Max(1,(int)Math.Round(scale*width)),h=Math.Max(1,(int)Math.Round(scale*height));
        if (alpha)
        {
            var preview=AlphaPreview.FromCapture(pixels,width,height,w,h,token);
            Photo=new Photo(width,height,w,h,preview,rgb16:pixels is ushort[],alpha:true);
            return;
        }
        Photo=pixels is ushort[] high
            ? new Photo(width,height,w,h,ReduceCore(high,width,height,w,h,token),rgb16:true)
            : new Photo(width,height,w,h,Reduce((byte[])pixels,width,height,w,h,token));
    }

    // Overlap weights in integer units. Each output pixel has total weight width*height.
    internal static byte[] Reduce(byte[] pixels,int width,int height,int w,int h,CancellationToken token)
    {
        return width==w && height==h ? pixels : ReduceCore(pixels,width,height,w,h,token);
    }

    private static byte[] ReduceCore<T>(T[] pixels,int width,int height,int w,int h,CancellationToken token)
        where T:unmanaged, System.Numerics.IBinaryInteger<T>
    {
        var preview=new byte[w*h*3];
        long area=(long)width*height*(typeof(T)==typeof(ushort) ? 257 : 1);
        var sums=new long[w*3];
        for (int y=0;y<h;y++)
        {
            token.ThrowIfCancellationRequested();
            Array.Clear(sums);
            int top=y*height,bottom=top+height;
            for (int sy=top/h;sy*h<bottom;sy++)
            {
                long dy=Math.Min((sy+1)*h,bottom)-Math.Max(sy*h,top);
                for (int x=0;x<w;x++)
                {
                    int left=x*width,right=left+width;
                    for (int sx=left/w;sx*w<right;sx++)
                    {
                        long weight=dy*(Math.Min((sx+1)*w,right)-Math.Max(sx*w,left));
                        int src=3*(sy*width+sx);
                        for (int c=0;c<3;c++) sums[3*x+c]+=long.CreateChecked(pixels[src+c])*weight;
                    }
                }
            }
            for (int i=0;i<sums.Length;i++) preview[y*sums.Length+i]=(byte)((sums[i]+area/2)/area);
        }
        return preview;
    }
}
