using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Desktop;
using CurveWarp.Editing;
using CurveWarp.Geometry;
using CurveWarp.Imaging;

// AC-026/027. Only the external acceptance runner knows this command.
static class DesktopPackageTrial
{
    static void Require(bool ok,string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static void Run(string directory)
    {
        if (Directory.Exists(directory)) throw new IOException("Choose a new trial folder.");
        Directory.CreateDirectory(directory);
        string FileAt(string name)=>Path.Combine(directory,name);
        var source=FileAt("grid.png");
        const int w=641,h=479;
        byte[] pixels=new byte[w*h*3];
        for (int y=0;y<h;y++)
        for (int x=0;x<w;x++)
        {
            int i=(y*w+x)*3;
            pixels[i]=(byte)(x%32==0 ? 255 : x%200);
            pixels[i+1]=(byte)(y%32==0 ? 255 : y%200);
            pixels[i+2]=(byte)((x+y)%256);
        }
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w,h,96,96,PixelFormats.Rgb24,null,pixels,w*3)));
        using (var stream=new FileStream(source,FileMode.CreateNew)) encoder.Save(stream);
        var original=File.ReadAllBytes(source);
        Trace Line(int y)=>new([Cubic.Line(new(65,y),new(565,y))]);
        var bound=new Session(PhotoFile.Load(source)).Bind(Line(240),true).Bind(Line(120)).Bind(Line(360));
        var state=bound.Edit(1,Line(126)).Edit(2,Line(354));
        var archive=FileAt("grid.curvewarp");
        SessionFile.Save(archive,source,new(state));
        var reopened=SessionFile.Open(archive).Restore(PhotoFile.Load(source)).State;
        Require(reopened.Features.Length==3 && reopened.Features[0].Protected &&
            reopened.Pixels.SequenceEqual(state.Pixels),"Session replay changed edits.");
        foreach (var (start,end) in new[]{(120,126),(240,240),(360,354)})
        for (int x=65;x<=565;x+=25)
            Require((reopened.Map.Forward(new(x,start))-new Point(x,end)).Length<.05,"Constraint drift.");

        var output=FileAt("retry.png");
        var existing=FileAt("existing.png");
        File.WriteAllBytes(existing,original);
        void CheckFiles()
        {
            Require(File.ReadAllBytes(source).SequenceEqual(original) &&
                File.ReadAllBytes(existing).SequenceEqual(original),"Source or existing file changed.");
            Require(!File.Exists(output) && !Directory.EnumerateFiles(directory,"*.tmp").Any(),"Partial export.");
        }
        try { PhotoExport.Save(reopened,existing,default,_=>{}); throw new Exception("Overwrite accepted."); }
        catch (IOException) {}
        CheckFiles();
        foreach (bool cancel in new[]{true,false})
        {
            using var stop=new CancellationTokenSource();
            try
            {
                PhotoExport.Save(reopened,output,stop.Token,message=>{
                    if (!message.EndsWith('%')) return;
                    if (cancel) stop.Cancel();
                    else throw new IOException("Injected package write failure");
                });
                throw new Exception("Interrupted export succeeded.");
            }
            catch (OperationCanceledException) when (cancel && stop.IsCancellationRequested) {}
            catch (IOException e) when (!cancel && e.Message=="Injected package write failure") {}
            CheckFiles();
        }
        PhotoExport.Save(reopened,output,default,_=>{});
        var saved=PhotoFile.Load(output);
        var reference=FinalRenderer.Render(state.Map,pixels,method:Interpolation.CatmullRom,antiAlias:true);
        Require(saved.Width==w && saved.Height==h && saved.Original.SequenceEqual(reference) &&
            !saved.Original.SequenceEqual(pixels),"Retry differs from the pre-save render.");
        Require(File.ReadAllBytes(source).SequenceEqual(original) && File.ReadAllBytes(existing).SequenceEqual(original)
            && !Directory.EnumerateFiles(directory,"*.tmp").Any(),"Retry changed inputs or left a temporary file.");
        using var process=System.Diagnostics.Process.GetCurrentProcess();
        var modules=process.Modules.Cast<System.Diagnostics.ProcessModule>().ToArray();
        foreach (var name in new[]{"coreclr.dll","hostfxr.dll","hostpolicy.dll"})
            Require(modules.Any(m=>string.Equals(m.FileName,Path.Combine(AppContext.BaseDirectory,name),
                StringComparison.OrdinalIgnoreCase)),"Missing private runtime module "+name);
        Require(!modules.Any(m=>m.FileName.Contains(@"\Adobe\",StringComparison.OrdinalIgnoreCase) ||
            m.FileName.EndsWith(".8bf",StringComparison.OrdinalIgnoreCase)),"Unexpected Adobe module.");
        Console.WriteLine("PASS private runtime, two edits, protection, save/reopen, overwrite refusal, cancellation, failure and exact retry.");
    }
}
