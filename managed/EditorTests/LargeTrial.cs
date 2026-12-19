using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CurveWarp.Desktop;
using CurveWarp.Editing;
using CurveWarp.Geometry;
using CurveWarp.Imaging;
using Trace=CurveWarp.Editing.Trace;

static class LargeTrial
{
    static void Check(bool ok,string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Run(string path)
    {
        var timer=Stopwatch.StartNew();
        var photo=PhotoFile.Load(path);
        int w=photo.Width,h=photo.Height;
        Console.WriteLine($"{photo.Format} {w} x {h}, load {timer.ElapsedMilliseconds} ms");
        int rows=PhotoExport.StripRows(w,h,16,photo.HasAlpha);
        Check((long)rows*w*photo.Channels*2<=16*1024*1024 && rows<h,"Oversized strip");
        foreach (var args in new[]{(8192,5464,1024L),(int.MaxValue,int.MaxValue,long.MaxValue)})
        {
            try { PhotoExport.CheckMemory(args.Item1,args.Item2,args.Item3,16,true); throw new Exception("Unsafe allocation"); }
            catch (IOException) {}
        }
        var line=new Trace([Cubic.Line(new(w*.25,h*.5),new(w*.75,h*.5))]);
        var state=new Session(photo).Bind(line).Edit(0,line.Transform(p=>p+new Point(0,Math.Min(12,h*.015))));
        timer.Restart();
        var source=PhotoExport.Decode<ushort>(photo,default,out _,true);
        var cached=new PhotoExport.Decoded(photo,source);
        var region=FinalRenderer.RenderRegion(state.Map,source,3011,2103,1920,1080,alpha:photo.HasAlpha);
        Console.WriteLine($"Decode + 1920 x 1080 {timer.ElapsedMilliseconds} ms, {rows} rows per strip");
        File.WriteAllBytes(path+".roi",MemoryMarshal.AsBytes(region.AsSpan()));
        byte[] Fingerprint()=>SHA256.HashData(MemoryMarshal.AsBytes(source.AsSpan()));
        var before=Fingerprint();
        try
        {
            FinalRenderer.RenderRegion(state.Map,source,0,0,w,rows,alpha:photo.HasAlpha,destination:source);
            throw new Exception("Allowed source alias");
        }
        catch (ArgumentException) {}
        string partial=path+".partial.png";
        for (int attempt=0;attempt<2;attempt++)
        {
            using var cancel=new CancellationTokenSource();
            try
            {
                PhotoExport.Save(state,partial,cancel.Token,message=>{
                    if (!message.EndsWith('%')) return;
                    if (attempt==0) cancel.Cancel();
                    else throw new IOException("Injected write failure");
                },cached:cached);
                throw new Exception("Published partial result");
            }
            catch (OperationCanceledException) when (attempt==0 && cancel.IsCancellationRequested) {}
            catch (IOException e) when (attempt==1 && e.Message=="Injected write failure") {}
            Check(!File.Exists(partial) && !Directory.EnumerateFiles(Path.GetDirectoryName(path)!,"*.tmp").Any(),"Partial output");
        }

        foreach (string suffix in new[]{".first.tif",".second.tif",".jpg"})
        {
            timer.Restart();
            bool reused=false;
            int percent=0;
            PhotoExport.Save(state,path+suffix,default,message=>{
                if (message=="Reusing inspection pixels") reused=true;
                if (!message.EndsWith('%')) return;
                int value=int.Parse(message[(message.LastIndexOf(' ')+1)..^1]);
                Check(value>percent && value<=100,"Non-monotone progress");
                percent=value;
            },cached:cached);
            Check(reused && percent==100,"Cache or progress failure");
            Console.WriteLine($"{suffix} {timer.ElapsedMilliseconds} ms, peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576d:F1} MiB");
        }
        Check(before.SequenceEqual(Fingerprint()),"Modified immutable source");
    }
}
