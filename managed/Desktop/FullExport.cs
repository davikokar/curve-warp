using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Editing;
using CurveWarp.Imaging;
using Microsoft.Win32;

namespace CurveWarp.Desktop;

public partial class Editor
{
    internal SaveFileDialog CreateFullExportDialog(Photo photo)
    {
        // Match the decoded source even if the file was renamed. The extension
        // stays off the suggested name so a new filter choice can still take effect.
        var source=photo.EncodedOriginal.AsSpan();
        bool canTiff=photo.Depth==16 || photo.HasAlpha;
        int filter=source is [0xff,0xd8,0xff,..] ? 2 :
            canTiff && TiffDirectory.IsTiff(source) ? 3 : 1;
        return new SaveFileDialog
        {
            InitialDirectory=PhotoDirectory,
            Title=$"Export full resolution · {photo.Format}",
            Filter=$"PNG · Lossless {photo.Format}|*.png|JPEG RGB8{(photo.HasAlpha ? " on white" : "")} · Quality {PhotoExport.JpegQuality}% (lossy)|*.jpg;*.jpeg"+
                (canTiff ? $"|TIFF {photo.Format} (uncompressed)|*.tif;*.tiff" : ""),
            FilterIndex=filter,AddExtension=false,OverwritePrompt=false,
            FileName=Path.GetFileNameWithoutExtension(photoPath)+"-corrected"
        };
    }

    private async void ExportFull(object sender,RoutedEventArgs e)
    {
        if (capture!=null) return;
        if (RadiusPending)
        {
            Refresh(RadiusHint,true);
            return;
        }
        if (State==null) return;
        var photo=State.Photo;
        int depth=photo.Depth;
        var dialog=CreateFullExportDialog(photo);
        if (ChooseImage(dialog,true,depth,photo.HasAlpha) is { } target)
        {
            string path=target.Path;
            if (JpegWarning(path,depth,photo.HasAlpha) is string warning &&
                MessageBox.Show(this,warning,
                    "Export RGB8 JPEG",MessageBoxButton.YesNo,MessageBoxImage.Information,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
            await SaveFull(target,reason=>ExportFailed(path,reason));
        }
    }

    internal static string? JpegWarning(string path,int depth,bool alpha)
    {
        if (PhotoExport.Format(path)!="JPEG") return null;
        var changes=alpha ? " Transparency will be composited on white." : "";
        if (depth==16) changes+=" Color depth will be reduced from 16 to 8 bits per channel.";
        return "JPEG uses lossy compression."+changes+" Save as JPEG?";
    }

    internal static string OutputPath(string path,int filterIndex) =>
        Path.HasExtension(path) && !path.EndsWith("-corrected",StringComparison.OrdinalIgnoreCase) ? path : path+(filterIndex switch { 2=>".jpg",3=>".tif",_=>".png" });

    private ExportTarget? ChooseImage(SaveFileDialog dialog,bool allowJpeg,int depth=8,bool alpha=false)
    {
        ExportTarget? target=null;
        // The native prompt would check the typed name before OutputPath adds the suffix.
        dialog.FileOk+=(_,e)=>
        {
            var path=OutputPath(dialog.FileName,dialog.FilterIndex);
            try
            {
                target=ExportTarget.Choose(path,photoPath,allowJpeg,depth,alpha,question=>
                    MessageBox.Show(this,question,"Replace image?",MessageBoxButton.YesNo,
                        MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes);
                e.Cancel=target==null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                e.Cancel=true;
                ExportFailed(path,ex.Message);
            }
        };
        return dialog.ShowDialog(this)==true ? target : null;
    }

    private void ExportFailed(string path,string reason) =>
        MessageBox.Show(this,$"{reason}\n\nDestination\n{path}","Image was not saved",
            MessageBoxButton.OK,MessageBoxImage.Warning);

    internal Task SaveFull(string path,Action<string>? onFailure=null) =>
        SaveFull(new ExportTarget(path),onFailure);

    internal Task SaveFull(ExportTarget target,Action<string>? onFailure=null)
    {
        string path=target.Path;
        if (!FullExport.IsEnabled || State==null || !Settled || RadiusPending)
            throw new InvalidOperationException("Finish a valid edit before export.");
        var snapshot=State;
        var inspectionAtStart=inspectionSource;
        var method=Method;
        bool antiAlias=AntiAlias.IsChecked==true;
        return RunSessionWork(Work.Export,"Checking final geometry…",async token=>
        {
            IProgress<string> progress=new Progress<string>(message=>{
                if (sessionWork?.Token==token && !token.IsCancellationRequested) Status.Text=message+" · Esc cancels";
            });
            await InspectionPending.WaitAsync(token);
            var cached=inspectionAtStart?.Decoded;
            await Task.Run(()=>PhotoExport.Save(snapshot,target,token,progress.Report,method,antiAlias,cached),token);
            return $"Saved {snapshot.Photo.Width} × {snapshot.Photo.Height} {(PhotoExport.Format(path)=="JPEG" ? "RGB8" : snapshot.Photo.Format)} {PhotoExport.Format(path)} · {path}";
        },onFailure,keepInspection:true,cancelLabel:"Cancel export");
    }
}

// Only a confirmed target can replace a file. Keep that approval tied to
// the selected path and recheck the file after a potentially long render.
internal sealed class ExportTarget(string path)
{
    internal string Path { get; }=path;
    private FileInfo? previous;
    internal bool Replacing => previous!=null;

    internal static ExportTarget? Choose(string path,string source,bool full,int depth,bool alpha,
        Func<string,bool> confirm)
    {
        if (PhotoExport.DestinationError(path,full,depth,alpha,allowExisting:true) is string reason)
            throw new IOException(reason);
        var file=new FileInfo(path);
        if (source.Length>0 && string.Equals(file.FullName,System.IO.Path.GetFullPath(source),StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a different filename to preserve the original photo.");
        var target=new ExportTarget(file.FullName);
        if (!file.Exists) return target;
        if (!confirm($"This file already exists. Replace it?\n\n{file.FullName}")) return null;
        target.previous=file;
        return target;
    }

    internal void Publish(string temp)
    {
        if (previous!=null)
        {
            var current=new FileInfo(Path);
            if (!current.Exists || current.Length!=previous.Length ||
                current.LastWriteTimeUtc!=previous.LastWriteTimeUtc || current.CreationTimeUtc!=previous.CreationTimeUtc)
                throw new IOException("The destination changed after confirmation. Check the file and export again.");
        }
        File.Move(temp,Path,overwrite:Replacing);
    }
}

internal static class PhotoExport
{
    internal const int JpegQuality=100;

    internal static int StripRows(int width,int height,int depth,bool alpha)
    {
        int stride=checked(width*(alpha ? 4 : 3)*(depth/8));
        return Math.Min(height,Math.Clamp(16*1024*1024/stride,1,256));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length,Load;
        public long TotalPhysical,FreePhysical,TotalPage,FreePage,TotalVirtual,FreeVirtual,Extended;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    internal static long Available()
    {
        long managed=GC.GetGCMemoryInfo().TotalAvailableMemoryBytes-GC.GetTotalMemory(false);
        var status=new MemoryStatus { Length=(uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status)
            ? Math.Min(managed,Math.Min(status.FreePhysical,status.FreePage)) : managed;
    }

    internal static void CheckMemory(int width,int height,long available,int depth=8,bool alpha=false,
        bool jpeg=false,bool cached=false)
    {
        long count=(long)width*height;
        int pixelBytes=(alpha ? 4 : 3)*(depth/8);
        if (width<=0 || height<=0 || depth is not (8 or 16) || count>Array.MaxLength/pixelBytes)
            throw new IOException("Image dimensions exceed the supported raster size.");
        long raster=count*pixelBytes;
        long band=(long)StripRows(width,height,depth,alpha)*width*pixelBytes;
        // Reserve codec workspace and a fixed margin. A cached source is already
        // charged against Available(). JPEG still uses the full-frame WPF encoder.
        long required=(cached ? 0 : raster)+raster+3*band+32L*1024*1024+(jpeg ? 9*count : 0);
        if (required>available)
            throw new IOException($"Insufficient memory. Need approximately {(required+1048575)/1048576} MiB free. Close other images and try again.");
    }

    internal sealed record Decoded(Photo Photo,Array Pixels);

    internal static string Format(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "JPEG",
        ".png" => "PNG",
        ".tif" or ".tiff" => "TIFF",
        _ => ""
    };

    internal static string? DestinationError(string path,bool allowJpeg,int depth=8,bool alpha=false,bool allowExisting=false)
    {
        if (allowJpeg && Format(path)=="") return depth==16 || alpha
            ? "Choose a filename ending in .png, .jpg, .jpeg, .tif or .tiff."
            : "Choose a filename ending in .png, .jpg or .jpeg.";
        if (Format(path)=="TIFF" && depth!=16 && !alpha) return "TIFF export requires an RGB16 or RGBA original.";
        if (!allowJpeg && Format(path)!="PNG")
            return "Choose a filename ending in .png.";
        if (Directory.Exists(path)) return "Choose a filename, not a folder.";
        if (!allowExisting && File.Exists(path)) return "Replacing an existing file requires confirmation.";
        return null;
    }

    internal static void Save(Session state,string path,CancellationToken token,Action<string> report,
        Interpolation method=Interpolation.CatmullRom,bool antiAlias=true,Decoded? cached=null) =>
        Save(state,new ExportTarget(path),token,report,method,antiAlias,cached);

    internal static void Save(Session state,ExportTarget target,CancellationToken token,Action<string> report,
        Interpolation method=Interpolation.CatmullRom,bool antiAlias=true,Decoded? cached=null)
    {
        if (DestinationError(target.Path,true,state.Photo.Depth,state.Photo.HasAlpha,target.Replacing) is string reason) throw new IOException(reason);
        state.ValidateFinal(token);
        var photo=state.Photo;
        if (photo.Depth==16) SavePixels<ushort>(state,target,token,report,method,antiAlias,cached);
        else SavePixels<byte>(state,target,token,report,method,antiAlias,cached);
    }

    internal static void RenderStrip<T>(Session state,T[] source,T[] strip,int top,int height,
        Interpolation method,bool antiAlias,CancellationToken token) where T : unmanaged, IEquatable<T>
    {
        FinalRenderer.RenderRegion(state.Map,source,0,top,state.Photo.Width,height,token,method:method,
            antiAlias:antiAlias,alpha:state.Photo.HasAlpha,destination:strip);
    }

    private static void SavePixels<T>(Session state,ExportTarget target,CancellationToken token,Action<string> report,
        Interpolation method,bool antiAlias,Decoded? cached) where T : unmanaged, IEquatable<T>
    {
        string path=target.Path;
        string format=Format(path);
        bool jpeg=format=="JPEG";
        var photo=state.Photo;
        int w=photo.Width,h=photo.Height;
        var reuse=ReferenceEquals(cached?.Photo,photo) ? cached.Pixels as T[] : null;
        CheckMemory(w,h,Available(),photo.Depth,photo.HasAlpha,jpeg,reuse!=null);
        report(reuse==null ? "Decoding original" : "Reusing inspection pixels");
        // Always recheck export metadata, including when inspection skipped those checks.
        var source=Decode<T>(photo,token,out var profiles,out var dpi,false,reuse);
        byte[]? profile=profiles==null ? null : ProfileBytes(profiles[0]);
        token.ThrowIfCancellationRequested();
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,Guid.NewGuid().ToString("N")+".tmp");
        var file=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536);
        try
        {
            using (file)
            {
                report("Rendering full resolution");
                int rows=StripRows(w,h,photo.Depth,photo.HasAlpha);
                var strip=new T[checked(w*rows*photo.Channels)];
                var encoded=jpeg ? new byte[checked(w*h*3)] : null;
                var expected=jpeg ? null : new List<byte[]>();
                using (StripEncoder? encoder=format switch
                {
                    "TIFF"=>new TiffStrips(file,photo,rows,dpi,profile),
                    "PNG"=>new PngStrips(file,photo,profile),
                    _=>null
                })
                {
                    int percent=0;
                    for (int top=0;top<h;top+=rows)
                    {
                        int height=Math.Min(rows,h-top);
                        RenderStrip(state,source,strip,top,height,method,antiAlias,token);
                        var samples=strip.AsSpan(0,w*height*photo.Channels);
                        if (encoded!=null) JpegPixels<T>(samples,encoded.AsSpan(3*w*top),photo.HasAlpha,token);
                        else
                        {
                            expected!.Add(StripDigest(strip,samples.Length,token));
                            encoder!.Write(MemoryMarshal.AsBytes(samples),token);
                        }
                        int next=(int)(100L*(top+height)/h);
                        if (next>percent) report($"Rendering full resolution · {next}%");
                        percent=next;
                        token.ThrowIfCancellationRequested();
                    }
                }
                report($"Writing {format}");
                token.ThrowIfCancellationRequested();
                if (encoded!=null)
                {
                    var encoder=new JpegBitmapEncoder { QualityLevel=JpegQuality };
                    var bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Rgb24,null,encoded,w*3);
                    encoder.Frames.Add(BitmapFrame.Create(bitmap,null,null,profiles));
                    encoder.Save(file);
                }
                token.ThrowIfCancellationRequested();
                file.Flush(true);
                report($"Verifying {format}");
                token.ThrowIfCancellationRequested();
                file.Position=0;
                BitmapDecoder decoder=format switch
                {
                    "JPEG"=>new JpegBitmapDecoder(file,Options,BitmapCacheOption.None),
                    "TIFF"=>new TiffBitmapDecoder(file,Options,BitmapCacheOption.None),
                    _=>new PngBitmapDecoder(file,Options,BitmapCacheOption.None)
                };
                if (decoder.Frames.Count!=1) throw new IOException("Unexpected image count.");
                var frame=decoder.Frames[0];
                if (frame.PixelWidth!=w || frame.PixelHeight!=h) throw new IOException($"{format} dimensions changed.");
                if (profile!=null && (frame.ColorContexts is not { Count:1 } saved ||
                    !profile.SequenceEqual(ProfileBytes(saved[0]))))
                    throw new IOException($"The {format} encoder could not preserve the embedded color profile.");
                if (jpeg) Copy<byte>(frame,null,token,false);
                else Copy<T>(frame,null,token,photo.HasAlpha,expected,strip);
            }
            token.ThrowIfCancellationRequested();
            target.Publish(temp);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    private const BitmapCreateOptions Options=BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat;

    internal static byte[] ProfileBytes(ColorContext context)
    {
        using var stream=context.OpenProfileStream();
        using var buffer=new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    // Composite in encoded space and quantize only once into the RGB8
    // JPEG frame. The native strip is immediately reusable.
    internal static void JpegPixels<T>(ReadOnlySpan<T> samples,Span<byte> rgb,bool alpha,CancellationToken token)
        where T : unmanaged
    {
        if (typeof(T)==typeof(ushort))
        {
            var words=MemoryMarshal.Cast<T,ushort>(samples);
            if (!alpha)
            {
                for (int i=0;i<words.Length;i++) rgb[i]=(byte)((words[i]+128)/257);
                return;
            }
            for (int i=0,j=0;i<words.Length;i+=4)
            {
                if ((i&65535)==0) token.ThrowIfCancellationRequested();
                double a=words[i+3]/65535.0;
                for (int c=0;c<3;c++) rgb[j++]=(byte)Math.Round(255-a*(65535-words[i+c])/257);
            }
        }
        else
        {
            var bgra=MemoryMarshal.AsBytes(samples);
            if (!alpha) { bgra.CopyTo(rgb); return; }
            for (int i=0,j=0;i<bgra.Length;i+=4)
            {
                if ((i&65535)==0) token.ThrowIfCancellationRequested();
                for (int c=2;c>=0;c--) rgb[j++]=(byte)(255-((255-bgra[i+c])*bgra[i+3]+127)/255);
            }
        }
    }

    internal static byte[] ToRgb8(ushort[] words,CancellationToken token,bool alpha=false)
    {
        var rgb=new byte[words.Length];
        for (int start=0;start<words.Length;)
        {
            token.ThrowIfCancellationRequested();
            int end=start+Math.Min(65536,words.Length-start);
            if (alpha) AlphaPreview.Convert(words.AsSpan(start,end-start),rgb.AsSpan(start));
            else for (int i=start;i<end;i++) rgb[i]=(byte)((words[i]+128)/257);
            start=end;
        }
        return rgb;
    }

    internal static byte[] Decode(Photo photo,CancellationToken token) => Decode<byte>(photo,token,out _);

    internal static T[] Decode<T>(Photo photo,CancellationToken token,out ReadOnlyCollection<ColorContext>? profiles,
        bool displayOnly=false) where T : unmanaged, IEquatable<T> =>
        Decode<T>(photo,token,out profiles,out _,displayOnly);

    private static T[] Decode<T>(Photo photo,CancellationToken token,out ReadOnlyCollection<ColorContext>? profiles,
        out (double X,double Y) dpi,bool displayOnly,T[]? reuse=null) where T : unmanaged, IEquatable<T>
    {
        token.ThrowIfCancellationRequested();
        if (photo.EncodedOriginal.IsDefaultOrEmpty) throw new IOException("Original photograph unavailable.");
        var bytes=ImmutableCollectionsMarshal.AsArray(photo.EncodedOriginal)!;
        using var stream=new MemoryStream(bytes,false);
        var decoder=BitmapDecoder.Create(stream,Options,BitmapCacheOption.None);
        var frame=decoder.Frames[0];
        if (frame.PixelWidth!=photo.Width || frame.PixelHeight!=photo.Height ||
            PhotoFile.ValidateFormat(decoder,bytes)!=(photo.Depth==16,photo.HasAlpha) ||
            (photo.Depth==16 ? typeof(T)!=typeof(ushort) : typeof(T)!=typeof(byte)))
            throw new NotSupportedException("Original image dimensions or depth changed.");
        dpi=(frame.DpiX,frame.DpiY);
        profiles=displayOnly ? null : CheckMetadata(decoder,frame,bytes);
        if (reuse!=null) return reuse;
        var pixels=new T[checked(photo.Width*photo.Height*photo.Channels)];
        Copy(frame,pixels,token,photo.HasAlpha);
        return pixels;
    }

    // Retain only ordered SHA-256 digests. Hash independent blocks in parallel
    // so a single hashing thread does not dominate large uncompressed exports.
    internal static byte[] StripDigest<T>(T[] buffer,int samples,CancellationToken token) where T : unmanaged
    {
        int block=256*1024/(typeof(T)==typeof(ushort) ? 2 : 1);
        int count=(samples-1)/block+1;
        var digest=new byte[32*count];
        var options=new ParallelOptions { CancellationToken=token,
            MaxDegreeOfParallelism=Math.Clamp(Environment.ProcessorCount-1,1,8) };
        Parallel.For(0,count,options,i=>{
            int offset=i*block;
            var data=MemoryMarshal.AsBytes(buffer.AsSpan(offset,Math.Min(block,samples-offset)));
            SHA256.HashData(data,digest.AsSpan(32*i,32));
        });
        return digest;
    }

    private static void Copy<T>(BitmapFrame frame,T[]? pixels,CancellationToken token,bool alpha,List<byte[]>? expected=null,T[]? scratch=null)
        where T : unmanaged, IEquatable<T>
    {
        bool high=typeof(T)==typeof(ushort);
        var format=frame.Format;
        if (alpha ? format!=(high ? PixelFormats.Rgba64 : PixelFormats.Bgra32)
            : high ? format!=PixelFormats.Rgb48
            : format!=PixelFormats.Bgr24 && format!=PixelFormats.Rgb24 && format!=PixelFormats.Bgr32)
            throw new IOException("Unexpected decoded channel layout.");
        int w=frame.PixelWidth,h=frame.PixelHeight,samples=w*(alpha ? 4 : 3),stride=samples*(high ? 2 : 1);
        BitmapSource rgb=high || alpha ? frame : new FormatConvertedBitmap(frame,PixelFormats.Rgb24,null,0);
        int block=scratch==null ? Math.Min(64,StripRows(w,h,high ? 16 : 8,alpha)) : scratch.Length/samples;
        var buffer=pixels ?? scratch ?? new T[samples*block];
        for (int y=0;y<h;y+=block)
        {
            token.ThrowIfCancellationRequested();
            int rows=Math.Min(block,h-y);
            // WPF array offsets count elements, stride counts bytes.
            rgb.CopyPixels(new Int32Rect(0,y,w,rows),buffer,stride,pixels==null ? 0 : y*samples);
            if (expected!=null && !StripDigest(buffer,rows*samples,token).AsSpan().SequenceEqual(expected[y/block]))
                throw new IOException("Lossless image verification failed. Export cancelled.");
        }
    }

    private static bool IsRgbProfile(ReadOnlySpan<byte> bytes) =>
        bytes.Length>=132 && BinaryPrimitives.ReadUInt32BigEndian(bytes)==bytes.Length &&
        bytes.Slice(16,4).SequenceEqual("RGB "u8) && bytes.Slice(36,4).SequenceEqual("acsp"u8);

    // Compare the original iCCP payload with the context WIC will pass to the encoder.
    private static void ValidateRgbProfile(ReadOnlySpan<byte> chunk,ColorContext context)
    {
        const string invalid="Invalid or incompatible RGB PNG profile.";
        int name=chunk.IndexOf((byte)0);
        if (name is <1 or >79 || chunk.Length<=name+2 || chunk[name+1]!=0)
            throw new NotSupportedException(invalid);
        var expected=ProfileBytes(context);
        if (!IsRgbProfile(expected))
            throw new NotSupportedException(invalid);
        using var compressed=new MemoryStream(chunk[(name+2)..].ToArray(),false);
        using var profile=new ZLibStream(compressed,CompressionMode.Decompress);
        Span<byte> buffer=stackalloc byte[4096];
        for (int offset=0;offset<expected.Length;)
        {
            int n=profile.Read(buffer);
            if (n==0 || n>expected.Length-offset || !buffer[..n].SequenceEqual(expected.AsSpan(offset,n)))
                throw new NotSupportedException(invalid);
            offset+=n;
        }
        if (profile.ReadByte()!=-1) throw new NotSupportedException(invalid);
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

    internal static ReadOnlyCollection<ColorContext>? CheckMetadata(BitmapDecoder decoder,BitmapFrame frame,byte[] bytes,TiffDirectory? tiff=null,bool display=false)
    {
        const string profile="Cannot preserve the embedded RGB profile from this photograph.";
        if (decoder is TiffBitmapDecoder)
        {
            var embedded=(tiff ?? new TiffDirectory(bytes)).Profile;
            if (embedded.IsEmpty) return null;
            if (IsRgbProfile(embedded) && frame.ColorContexts!=null)
                foreach (var context in frame.ColorContexts)
                    if (embedded.SequenceEqual(ProfileBytes(context))) return new([context]);
            throw new NotSupportedException(profile);
        }
        if (decoder is JpegBitmapDecoder)
        {
            var orientation=(frame.Metadata as BitmapMetadata)?.GetQuery("/app1/ifd/{ushort=274}");
            if (!display && orientation!=null && Convert.ToInt32(orientation)!=1)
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
                int length=BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(pos));
                if (length<0 || length>bytes.Length-pos-12) throw new IOException("Invalid PNG chunk.");
                var type=bytes.AsSpan(pos+4,4);
                if (type.SequenceEqual("iCCP"u8))
                {
                    if (profiles!=null || frame.ColorContexts is not { Count:1 } contexts)
                        throw new NotSupportedException(profile);
                    if (display || frame.Format!=PixelFormats.Bgr24 && frame.Format!=PixelFormats.Rgb24)
                        ValidateRgbProfile(bytes.AsSpan(pos+8,length),contexts[0]);
                    profiles=contexts;
                }
                if (type.SequenceEqual("eXIf"u8) || type.SequenceEqual("acTL"u8) || type.SequenceEqual("tRNS"u8))
                    throw new NotSupportedException("PNG EXIF, animation and color-key transparency are unsupported.");
                if (type.SequenceEqual("IEND"u8)) return profiles;
                pos+=length+12;
            }
            throw new IOException("Incomplete PNG.");
        }
        else if (decoder is not BmpBitmapDecoder || BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(14))>40)
            throw new NotSupportedException("Choose an unprofiled JPEG, PNG or basic BMP for export.");
        return null;
    }
}
