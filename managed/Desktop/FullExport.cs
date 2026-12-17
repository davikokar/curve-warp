using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Editing;
using CurveWarp.Imaging;
using Microsoft.Win32;

namespace CurveWarp.Desktop;

public partial class Editor
{
    private async void ExportFull(object sender,RoutedEventArgs e)
    {
        if (Radius.Text!=CurrentRadius)
        {
            Refresh("Set the edited radius or press Esc in the radius box before export.",true);
            return;
        }
        var dialog=new SaveFileDialog
        {
            Title="Export full resolution · RGB8",
            Filter=$"PNG · Lossless|*.png|JPEG · Quality {PhotoExport.JpegQuality}% (lossy)|*.jpg;*.jpeg",AddExtension=false,OverwritePrompt=false,
            FileName=Path.GetFileNameWithoutExtension(photoName)+"-corrected"
        };
        if (ChooseNewImage(dialog,true) is string path)
            await SaveFull(path,reason=>ExportFailed(path,reason));
    }

    internal static string OutputPath(string path,int filterIndex) =>
        Path.HasExtension(path) && !path.EndsWith("-corrected",StringComparison.OrdinalIgnoreCase) ? path : path+(filterIndex==2 ? ".jpg" : ".png");

    private string? ChooseNewImage(SaveFileDialog dialog,bool allowJpeg)
    {
        string? path=null;
        dialog.FileOk+=(_,e)=>
        {
            path=OutputPath(dialog.FileName,dialog.FilterIndex);
            if (PhotoExport.DestinationError(path,allowJpeg) is not string reason) return;
            e.Cancel=true;
            ExportFailed(path,reason);
        };
        return dialog.ShowDialog(this)==true ? path : null;
    }

    private void ExportFailed(string path,string reason) =>
        MessageBox.Show(this,$"{reason}\n\nDestination\n{path}","Image was not saved",
            MessageBoxButton.OK,MessageBoxImage.Warning);

    internal Task SaveFull(string path,Action<string>? onFailure=null)
    {
        if (!FullExport.IsEnabled || State==null || Canvas.Invalid ||
            busy || loading || Radius.Text!=CurrentRadius)
            throw new InvalidOperationException("Finish a valid edit before export.");
        var snapshot=State;
        var method=Method;
        bool antiAlias=AntiAlias.IsChecked==true;
        return RunSessionWork("Checking final geometry…",async token=>
        {
            IProgress<string> progress=new Progress<string>(message=>{
                if (sessionWork?.Token==token && !token.IsCancellationRequested) Status.Text=message+" · Esc cancels";
            });
            await Task.Run(()=>PhotoExport.Save(snapshot,path,token,progress.Report,method,antiAlias),token);
            return $"Saved {snapshot.Photo.Width} × {snapshot.Photo.Height} RGB8 {PhotoExport.Format(path)} · {path}";
        },onFailure);
    }
}

internal static class PhotoExport
{
    internal const int JpegQuality=100;

    internal static void CheckMemory(int width,int height,long available)
    {
        // Budget native decoder, bitmap, encoder and verification storage alongside managed pixels.
        long count=(long)width*height;
        if (count>Array.MaxLength/3 || count*18>available)
            throw new IOException("Insufficient memory for full-resolution export. Try a smaller photograph.");
    }

    internal static string Format(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "JPEG",
        ".png" => "PNG",
        _ => ""
    };

    internal static string? DestinationError(string path,bool allowJpeg)
    {
        if (allowJpeg && Format(path)=="") return "Choose a filename ending in .png, .jpg or .jpeg.";
        if (!allowJpeg && Format(path)!="PNG")
            return "Choose a filename ending in .png.";
        if (File.Exists(path) || Directory.Exists(path))
            return "Choose a new filename. Existing files are never replaced.";
        return null;
    }

    internal static void Save(Session state,string path,CancellationToken token,Action<string> report,
        Interpolation method=Interpolation.CatmullRom,bool antiAlias=true)
    {
        if (DestinationError(path,true) is string reason) throw new IOException(reason);
        string format=Format(path);
        bool jpeg=format=="JPEG";
        state.ValidateFinal(token);
        var photo=state.Photo;
        int w=photo.Width,h=photo.Height;
        var memory=GC.GetGCMemoryInfo();
        CheckMemory(w,h,memory.TotalAvailableMemoryBytes-GC.GetTotalMemory(false));
        report("Decoding original");
        var source=Decode(photo,token,out var profiles);
        report("Rendering full resolution");
        var pixels=FinalRenderer.Render(state.Map,source,token,p=>report($"Rendering full resolution · {p}%"),
            method:method,antiAlias:antiAlias);
        token.ThrowIfCancellationRequested();
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,Guid.NewGuid().ToString("N")+".tmp");
        report($"Writing {format}");
        var file=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
        try
        {
            using (file)
            {
                BitmapEncoder encoder=jpeg ? new JpegBitmapEncoder { QualityLevel=JpegQuality } : new PngBitmapEncoder();
                var bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Rgb24,null,pixels,w*3);
                encoder.Frames.Add(BitmapFrame.Create(bitmap,null,null,profiles));
                encoder.Save(file);
                if (!jpeg) RemoveEncoderMetadata(file,profiles!=null,token);
                file.Flush(true);
                token.ThrowIfCancellationRequested();
                report($"Verifying {format}");
                file.Position=0;
                BitmapDecoder decoder=jpeg ? new JpegBitmapDecoder(file,Options,BitmapCacheOption.None)
                    : new PngBitmapDecoder(file,Options,BitmapCacheOption.None);
                var frame=decoder.Frames[0];
                if (frame.PixelWidth!=w || frame.PixelHeight!=h) throw new IOException($"{format} dimensions changed.");
                if (profiles!=null && (frame.ColorContexts is not { Count:1 } saved ||
                    !ProfileBytes(profiles[0]).SequenceEqual(ProfileBytes(saved[0]))))
                    throw new IOException($"The {format} encoder could not preserve the embedded color profile.");
                Copy(frame,pixels,true,token,exact:!jpeg);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp,path,false);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    // WPF adds sRGB, gamma and 96 dpi even to untagged inputs. Compact our own
    // RGB PNG in place, retaining critical chunks and the original ICC profile with their CRCs.
    private static void RemoveEncoderMetadata(FileStream file,bool keepProfile,CancellationToken token)
    {
        long read=8,write=8;
        Span<byte> header=stackalloc byte[8];
        var buffer=new byte[65536];
        while (read<file.Length)
        {
            file.Position=read;
            file.ReadExactly(header);
            long size=12L+BinaryPrimitives.ReadUInt32BigEndian(header);
            if (size>file.Length-read) throw new IOException("Incomplete encoded PNG.");
            if ((header[4]&32)!=0 && !(keepProfile && header[4..].SequenceEqual("iCCP"u8)))
            { read+=size; continue; }
            if (read==write) { read+=size; write+=size; continue; }
            while (size>0)
            {
                token.ThrowIfCancellationRequested();
                int n=(int)Math.Min(size,buffer.Length);
                file.Position=read;
                file.ReadExactly(buffer.AsSpan(0,n));
                file.Position=write;
                file.Write(buffer,0,n);
                read+=n;
                write+=n;
                size-=n;
            }
        }
        file.SetLength(write);
    }

    private const BitmapCreateOptions Options=BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat;

    private static byte[] ProfileBytes(ColorContext context)
    {
        using var stream=context.OpenProfileStream();
        using var buffer=new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    internal static byte[] Decode(Photo photo,CancellationToken token) => Decode(photo,token,out _);

    internal static byte[] DecodeForDisplay(Photo photo,CancellationToken token) =>
        Decode(photo,token,out _,true);

    private static byte[] Decode(Photo photo,CancellationToken token,out ReadOnlyCollection<ColorContext>? profiles,
        bool displayOnly=false)
    {
        token.ThrowIfCancellationRequested();
        if (photo.EncodedOriginal.IsDefaultOrEmpty) throw new IOException("Original photograph unavailable.");
        var bytes=ImmutableCollectionsMarshal.AsArray(photo.EncodedOriginal)!;
        using var stream=new MemoryStream(bytes,false);
        var decoder=BitmapDecoder.Create(stream,Options,BitmapCacheOption.None);
        var frame=decoder.Frames[0];
        if (decoder.Frames.Count!=1 || frame.PixelWidth!=photo.Width || frame.PixelHeight!=photo.Height ||
            (frame.Format!=PixelFormats.Rgb24 && frame.Format!=PixelFormats.Bgr24 && frame.Format!=PixelFormats.Bgr32))
            throw new NotSupportedException("Export requires a single opaque RGB8 photograph.");
        profiles=displayOnly ? null : CheckMetadata(decoder,frame,bytes);
        var pixels=new byte[checked(photo.Width*photo.Height*3)];
        Copy(frame,pixels,false,token);
        return pixels;
    }

    private static void Copy(BitmapFrame frame,byte[] pixels,bool verify,CancellationToken token,bool exact=true)
    {
        int w=frame.PixelWidth,h=frame.PixelHeight,stride=w*3;
        var rgb=new FormatConvertedBitmap(frame,PixelFormats.Rgb24,null,0);
        var buffer=verify ? new byte[stride*Math.Min(64,h)] : pixels;
        for (int y=0;y<h;y+=64)
        {
            token.ThrowIfCancellationRequested();
            int rows=Math.Min(64,h-y);
            rgb.CopyPixels(new Int32Rect(0,y,w,rows),buffer,stride,verify?0:y*stride);
            if (verify && exact && !pixels.AsSpan(y*stride,rows*stride).SequenceEqual(buffer.AsSpan(0,rows*stride)))
                throw new IOException("PNG verification failed. Export cancelled.");
        }
    }

    // Windows may return an EXIF color space alongside the embedded JPEG profile.
    // Match the actual APP2 bytes so EXIF cannot substitute a different profile.
    private static byte[]? JpegProfile(ReadOnlySpan<byte> bytes)
    {
        byte[][]? parts=null;
        const string invalid="Invalid or incomplete JPEG color profile.";
        int pos=2;
        while (pos<bytes.Length)
        {
            if (bytes[pos]!=0xff) throw new IOException("Invalid JPEG metadata.");
            while (pos<bytes.Length && bytes[pos]==0xff) pos++;
            if (pos==bytes.Length) throw new IOException("Incomplete JPEG header.");
            byte marker=bytes[pos++];
            if (marker is 0xda or 0xd9) break;
            if (marker is 1 or >=0xd0 and <=0xd7) continue;
            if (bytes.Length-pos<2) throw new IOException("Missing JPEG segment length.");
            int length=BinaryPrimitives.ReadUInt16BigEndian(bytes[pos..]);
            if (length<2 || length>bytes.Length-pos) throw new IOException("Invalid JPEG segment length.");
            var data=bytes.Slice(pos+2,length-2);
            pos+=length;
            if (marker!=0xe2 || !data.StartsWith("ICC_PROFILE\0"u8)) continue;
            if (data.Length<=14) throw new IOException(invalid);
            int index=data[12]-1,count=data[13];
            parts??=new byte[count][];
            if (count!=parts.Length || index<0 || index>=count || parts[index]!=null)
                throw new IOException(invalid);
            parts[index]=data[14..].ToArray();
        }
        if (parts==null) return null;
        if (parts.Any(p=>p==null)) throw new IOException(invalid);
        return parts.SelectMany(p=>p).ToArray();
    }

    private static ReadOnlyCollection<ColorContext>? CheckMetadata(BitmapDecoder decoder,BitmapFrame frame,ReadOnlySpan<byte> bytes)
    {
        const string profile="Cannot preserve the embedded RGB profile from this photograph.";
        if (decoder is JpegBitmapDecoder)
        {
            var orientation=(frame.Metadata as BitmapMetadata)?.GetQuery("/app1/ifd/{ushort=274}");
            if (orientation!=null && Convert.ToInt32(orientation)!=1)
                throw new NotSupportedException("Export requires normal EXIF orientation.");
            var embedded=JpegProfile(bytes);
            if (embedded==null) return null;
            if (frame.ColorContexts!=null)
                foreach (var context in frame.ColorContexts)
                    if (ProfileBytes(context).SequenceEqual(embedded)) return new([context]);
            throw new NotSupportedException(profile);
        }
        else if (decoder is PngBitmapDecoder)
        {
            ReadOnlyCollection<ColorContext>? profiles=null;
            // WIC may not expose all PNG metadata via BitmapFrame.
            for (int pos=8;pos<=bytes.Length-12;)
            {
                int length=BinaryPrimitives.ReadInt32BigEndian(bytes[pos..]);
                if (length<0 || length>bytes.Length-pos-12) throw new IOException("Invalid PNG chunk.");
                var type=bytes.Slice(pos+4,4);
                if (type.SequenceEqual("iCCP"u8))
                {
                    if (profiles!=null || frame.ColorContexts is not { Count:1 } contexts)
                        throw new NotSupportedException(profile);
                    profiles=contexts;
                }
                if (type.SequenceEqual("eXIf"u8) || type.SequenceEqual("acTL"u8) || type.SequenceEqual("tRNS"u8))
                    throw new NotSupportedException("PNG EXIF, animation and transparency are unsupported for export.");
                if (type.SequenceEqual("IEND"u8)) return profiles;
                pos+=length+12;
            }
            throw new IOException("Incomplete PNG.");
        }
        else if (decoder is not BmpBitmapDecoder || BinaryPrimitives.ReadUInt32LittleEndian(bytes[14..])>40)
            throw new NotSupportedException("Choose an unprofiled JPEG, PNG or basic BMP for export.");
        return null;
    }
}
