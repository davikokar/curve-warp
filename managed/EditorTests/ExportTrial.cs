using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using CurveWarp.Desktop;
using CurveWarp.Editing;
using CurveWarp.Geometry;
using CurveWarp.Imaging;
using Trace=CurveWarp.Editing.Trace;

static class ExportTrial
{
    public static void Run(string path)
    {
        var photo=PhotoFile.Load(path);
        if (photo.Depth==16) RunPixels<ushort>(path,photo);
        else RunPixels<byte>(path,photo);
    }

    static void RunPixels<T>(string path,Photo photo) where T : unmanaged, IEquatable<T>
    {
        T[] Decode(Photo input)=>PhotoExport.Decode<T>(input,default,out _);
        void Write(string file,T[] data)=>File.WriteAllBytes(file,MemoryMarshal.AsBytes(data.AsSpan()));
        int w=photo.Width,h=photo.Height;
        var original=new Session(photo);
        bool tiff=PhotoExport.Format(path)=="TIFF";
        string ext=tiff ? ".tif" : ".png";
        string output=path+ext;
        if (path.Contains(".reject."))
        {
            try { PhotoExport.Save(original,output,default,_=>{}); }
            catch (NotSupportedException e) when (!File.Exists(output)) { Console.WriteLine(e.Message); return; }
            throw new Exception("Accepted unsupported file.");
        }
        var line=new Trace([Cubic.Line(new(w*.25,h*.5),new(w*.75,h*.5))]);
        var bound=original.Bind(line);
        var state=bound.Edit(0,line.Transform(p=>p+new Point(0,Math.Min(12,h*.015))));
        if (w==8192)
        {
            var timer=Stopwatch.StartNew();
            var source=PhotoExport.Decode<T>(photo,default,out _,true);
            long decode=timer.ElapsedMilliseconds;
            var crop=FinalRenderer.RenderRegion(state.Map,source,3011,2103,1920,1080,alpha:photo.HasAlpha);
            Console.WriteLine($"Inspection decode {decode} ms, 1920 x 1080 region {timer.ElapsedMilliseconds-decode} ms, peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
            Write(path+".region",crop);
        }
        if (w<2000)
        {
            var bytes=Decode(photo);
            if (photo.Depth==16 || photo.HasAlpha)
            {
                string project=path+".curvewarp";
                SessionFile.Save(project,path,new(state,0));
                var restored=SessionFile.Open(project).Restore(PhotoFile.Load(path)).State;
                if (!FinalRenderer.Render(restored.Map,Decode(restored.Photo),alpha:photo.HasAlpha).SequenceEqual(FinalRenderer.Render(state.Map,bytes,alpha:photo.HasAlpha)))
                    throw new Exception("Native session replay differs.");
                long insufficient=(photo.HasAlpha ? 18L*(photo.Depth/8) : 18L)*w*h;
                try { PhotoExport.CheckMemory(w,h,insufficient,photo.Depth,photo.HasAlpha); throw new Exception("Channel budget ignored."); }
                catch (IOException) {}
            }
            foreach (var method in new[]{Interpolation.Mitchell,Interpolation.Lanczos3,Interpolation.Bilinear})
                Write(path+"."+method,FinalRenderer.Render(state.Map,bytes,method:method,alpha:photo.HasAlpha));
            if (photo.HasAlpha)
            {
                File.WriteAllBytes(path+".preview",photo.Original);
                File.WriteAllBytes(path+".edited",state.Pixels);
            }
            Write(path+".rgb",bytes);
            PhotoExport.Save(original,path+".identity"+ext,default,_=>{});
            try { PhotoExport.Save(original,path+".identity"+ext,default,_=>{}); throw new Exception("Overwrite"); }
            catch (IOException) {}
            using var writer=new BinaryWriter(File.Create(path+".samples"));
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++)
            {
                if (x%13>0 && x%128>1 && x!=w-1 && y%128>1 && y!=h-1) continue;
                var p=state.Map.Inverse(new(x+.5,y+.5));
                writer.Write(x); writer.Write(y); writer.Write(p.X-.5); writer.Write(p.Y-.5);
            }
            foreach (var phase in new[]{"Rendering full resolution ·","Verifying "+PhotoExport.Format(output)})
            {
                using var stop=new CancellationTokenSource();
                try
                {
                    PhotoExport.Save(state,output,stop.Token,s=>{ if (s.StartsWith(phase)) stop.Cancel(); });
                    throw new Exception("Cancellation ignored.");
                }
                catch (OperationCanceledException) when (!File.Exists(output)) {}
            }
            // Destination created by another writer after preflight.
            try
            {
                PhotoExport.Save(state,output,default,s=>{ if (s=="Verifying "+PhotoExport.Format(output)) File.WriteAllText(output,"keep"); });
                throw new Exception("Replaced destination.");
            }
            catch (IOException) when (File.ReadAllText(output)=="keep") {}
            output=path+".render"+ext;
        }
        var watch=Stopwatch.StartNew();
        PhotoExport.Save(state,output,default,message=>{
            if (!message.Contains('%')) Console.WriteLine($"{message} at {watch.ElapsedMilliseconds} ms");
        });
        Console.WriteLine($"{w} x {h}: {watch.ElapsedMilliseconds} ms total, peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
        if (w<2000)
        {
            if (photo.Depth==16 || photo.HasAlpha)
                PhotoExport.Save(state,path+(tiff ? ".cross.png" : ".cross.tiff"),default,_=>{});
            string jpg=path+".render.jpg";
            using var cancel=new CancellationTokenSource();
            try
            {
                PhotoExport.Save(state,jpg,cancel.Token,s=>{ if (s=="Verifying JPEG") cancel.Cancel(); });
                throw new Exception("JPEG cancellation ignored.");
            }
            catch (OperationCanceledException) when (!File.Exists(jpg)) {}
            watch.Restart();
            PhotoExport.Save(state,jpg,default,_=>{});
            Console.WriteLine($"JPEG {watch.ElapsedMilliseconds} ms, peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
            var serial=FinalRenderer.Render(state.Map,Decode(photo),workers:1,alpha:photo.HasAlpha);
            if (photo.HasAlpha)
            {
                var white=new byte[3*w*h];
                PhotoExport.JpegPixels<T>(serial,white,true,default);
                File.WriteAllBytes(path+".white",white);
            }
            if (!serial.SequenceEqual(Decode(PhotoFile.Load(output))))
                throw new Exception("Parallel result differs.");
        }
    }
}
