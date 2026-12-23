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
    internal byte[] Pixels { get; }
    internal byte[] Profile { get; }

    [DllImport("kernel32.dll",SetLastError=true)]
    internal static extern nint MapViewOfFile(SafeFileHandle mapping,uint access,uint high,uint low,nuint bytes);
    [DllImport("kernel32.dll")]
    internal static extern bool UnmapViewOfFile(nint address);

    internal static RgbCapture Read(int width,int height,byte[] header,CancellationToken token)
    {
        if (header.Length!=56 || !Environment.Is64BitProcess) throw new InvalidDataException();
        using var mapping=new SafeFileHandle((nint)BitConverter.ToInt64(header,0),true);
        int stride=BitConverter.ToInt32(header,8),length=BitConverter.ToInt32(header,12);
        int profileSize=BitConverter.ToInt32(header,16);
        if (mapping.IsInvalid || width is <=0 or >300000 || height is <=0 or >300000 ||
            stride!=width*3 || length!=(long)stride*height || length>512*1024*1024 ||
            profileSize is <0 or >16*1024*1024 || BitConverter.ToUInt32(header,20)!=0)
            throw new InvalidDataException("Invalid RGB8 capture layout.");
        token.ThrowIfCancellationRequested();
        if ((long)length+profileSize+96*1024*1024>PhotoExport.Available())
            throw new IOException("Insufficient memory for RGB8 inspection.");
        var address=MapViewOfFile(mapping,4,0,0,(nuint)(length+profileSize)); // FILE_MAP_READ
        if (address==0) throw new IOException("Cannot open the RGB8 capture.");
        byte[] pixels,profile;
        try
        {
            pixels=GC.AllocateUninitializedArray<byte>(length);
            profile=new byte[profileSize];
            using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (int i=0;i<length;i+=1024*1024)
            {
                token.ThrowIfCancellationRequested();
                int n=Math.Min(length-i,1024*1024);
                Marshal.Copy(address+i,pixels,i,n);
                digest.AppendData(pixels,i,n);
            }
            if (profileSize!=0) Marshal.Copy(address+length,profile,0,profileSize);
            digest.AppendData(profile);
            if (!digest.GetHashAndReset().AsSpan().SequenceEqual(header.AsSpan(24)))
                throw new InvalidDataException("RGB8 capture integrity check failed.");
        }
        finally { UnmapViewOfFile(address); }
        mapping.Dispose();
        return new(width,height,pixels,profile,token);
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

    private RgbCapture(int width,int height,byte[] pixels,byte[] profile,CancellationToken token)
    {
        Pixels=pixels;
        Profile=profile;
        double scale=Math.Min(1,1024.0/Math.Max(width,height));
        int w=Math.Max(1,(int)Math.Round(scale*width)),h=Math.Max(1,(int)Math.Round(scale*height));
        Photo=new Photo(width,height,w,h,Reduce(pixels,width,height,w,h,token));
    }

    // Overlap weights in integer units. Each output pixel has total weight width*height.
    internal static byte[] Reduce(byte[] pixels,int width,int height,int w,int h,CancellationToken token)
    {
        if (width==w && height==h) return pixels;
        var preview=new byte[w*h*3];
        long area=(long)width*height;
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
                        for (int c=0;c<3;c++) sums[3*x+c]+=pixels[src+c]*weight;
                    }
                }
            }
            for (int i=0;i<sums.Length;i++) preview[y*sums.Length+i]=(byte)((sums[i]+area/2)/area);
        }
        return preview;
    }
}
