using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace CurveWarp.Desktop;

// WIC straight buffers are BGRA8 or RGBA16. Display is always straight BGRA8.
// Reduce in associated color before quantization, never against a background.
internal static class AlphaPreview
{
    public static byte[] Create(BitmapFrame frame,int width,int height,bool high,CancellationToken token)
    {
        int w=frame.PixelWidth,h=frame.PixelHeight;
        return Create(w,h,width,height,high,token,(top,lines,buffer,stride)=>
            frame.CopyPixels(new Int32Rect(0,top,w,lines),buffer,stride,0));
    }

    internal static byte[] FromCapture(Array pixels,int w,int h,int width,int height,CancellationToken token) =>
        Create(w,h,width,height,pixels is ushort[],token,(top,lines,buffer,stride)=>
            Buffer.BlockCopy(pixels,top*stride,buffer,0,lines*stride));

    private static byte[] Create(int w,int h,int width,int height,bool high,CancellationToken token,
        Action<int,int,Array,int> read)
    {
        int stride=checked(w*(high ? 8 : 4));
        var result=new byte[width*height*4];
        if (width==w && height==h)
        {
            if (!high) { read(0,h,result,stride); return result; }
            var words=new ushort[result.Length];
            read(0,h,words,stride);
            Convert(words,result);
            return result;
        }

        // Integer overlap units: every output bin covers exactly w*h units.
        // Each source pixel overlaps at most two bins along either axis.
        var row=new double[width*4];
        var next=new double[row.Length];
        var strip=new byte[stride*Math.Min(32,h)];
        double scale=high ? 257 : 1;
        for (int top=0;top<h;top+=32)
        {
            token.ThrowIfCancellationRequested();
            int lines=Math.Min(32,h-top);
            read(top,lines,strip,stride);
            for (int y=top;y<top+lines;y++)
            {
                var bytes=strip.AsSpan((y-top)*stride,stride);
                var words=MemoryMarshal.Cast<byte,ushort>(bytes);
                int dy=(int)((long)y*height/h);
                long remaining=(dy+1L)*h-(long)y*height;
                int first=(int)Math.Min(remaining,height);
                for (int x=0;x<w;x++)
                {
                    int i=4*x,dx=(int)((long)x*width/w);
                    int left=(int)Math.Min((dx+1L)*w-(long)x*width,width);
                    double a=high ? words[i+3] : bytes[i+3];
                    double b=a*(high ? words[i+2] : bytes[i]);
                    double g=a*(high ? words[i+1] : bytes[i+1]);
                    double r=a*(high ? words[i] : bytes[i+2]);
                    Add(row,dx,left*first,b,g,r,a);
                    if (left<width) Add(row,dx+1,(width-left)*first,b,g,r,a);
                    if (first<height)
                    {
                        Add(next,dx,left*(height-first),b,g,r,a);
                        if (left<width) Add(next,dx+1,(width-left)*(height-first),b,g,r,a);
                    }
                }
                if (remaining>height) continue;
                for (int k=0;k<row.Length;k+=4)
                {
                    int pos=dy*row.Length+k;
                    double coverage=row[k+3];
                    result[pos+3]=(byte)Math.Round(coverage/(scale*w*h));
                    if (result[pos+3]==0) continue;
                    for (int c=0;c<3;c++) result[pos+c]=(byte)Math.Round(row[k+c]/(coverage*scale));
                }
                (row,next)=(next,row);
                Array.Clear(next);
            }
        }
        return result;
    }

    private static void Add(double[] row,int x,int weight,double b,double g,double r,double a)
    {
        int i=x*4;
        row[i]+=weight*b;
        row[i+1]+=weight*g;
        row[i+2]+=weight*r;
        row[i+3]+=weight*a;
    }

    internal static void Convert(ReadOnlySpan<ushort> words,Span<byte> bgra)
    {
        for (int i=0;i<words.Length;i+=4)
        {
            bgra[i]=(byte)((words[i+2]+128)/257);
            bgra[i+1]=(byte)((words[i+1]+128)/257);
            bgra[i+2]=(byte)((words[i]+128)/257);
            bgra[i+3]=(byte)((words[i+3]+128)/257);
        }
    }
}
