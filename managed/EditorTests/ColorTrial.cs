using System.IO;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CurveWarp.Desktop;
using CurveWarp.Editing;
using CurveWarp.Geometry;
using CurveWarp.Imaging;

static class ColorTrial
{
    static void Check(bool ok,string message)
    {
        if (!ok) throw new Exception(message);
    }

    static byte[] Pixels(BitmapSource bitmap)
    {
        int stride=bitmap.PixelWidth*bitmap.Format.BitsPerPixel/8;
        var result=new byte[stride*bitmap.PixelHeight];
        bitmap.CopyPixels(result,stride,0);
        return result;
    }

    public static void Run(string folder)
    {
        var device=MonitorProfile.Device(IntPtr.Zero);
        try { Console.WriteLine($"{device} monitor: {RgbProfile.Parse(MonitorProfile.Read(device)).Name}"); }
        catch (Exception e) { Console.WriteLine("Monitor lookup: "+e.Message); }
        foreach (var line in File.ReadLines(Path.Combine(folder,"cases.txt")))
        {
            var fields=line.Split('|');
            var path=Path.Combine(folder,fields[0]);
            var photo=PhotoFile.Load(path);
            var target=File.ReadAllBytes(fields[1]);
            var transform=DisplayTransform.Create(photo,target);
            Check(transform.Warning==null,transform.Warning ?? "");
            Console.WriteLine(fields[0]+" "+transform.Description);
            Array samples=photo.Depth==16 ? PhotoExport.Decode<ushort>(photo,default,out _)
                : PhotoExport.Decode<byte>(photo,default,out _);
            if (samples is byte[] raw) File.WriteAllBytes(path+".decoded",raw);
            var result=transform.Convert(samples,photo.HasAlpha);
            File.WriteAllBytes(path+".display",result);
            if (fields[0]=="display.png")
            {
                using var cancel=new CancellationTokenSource();
                cancel.Cancel();
                try { transform.Convert(samples,false,cancel.Token); throw new Exception("Cancellation ignored"); }
                catch (OperationCanceledException) {}
                var times=new List<double>();
                for (int i=0;i<15;i++)
                {
                    var timer=System.Diagnostics.Stopwatch.StartNew();
                    var frame=PhotoFile.Bitmap(photo,photo.Original);
                    var managed=transform.Preview(frame);
                    times.Add(timer.Elapsed.TotalMilliseconds);
                    Check(managed==transform.Preview(frame),"Reconverted cached preview");
                }
                Console.WriteLine($"512 square bitmap + conversion median {times.Order().ElementAt(7):F2} ms");
            }
            if (samples is ushort[] words)
            {
                var rounded=PhotoExport.ToRgb8(words,default,photo.HasAlpha);
                Check(!transform.Convert(rounded,photo.HasAlpha).SequenceEqual(result),"Lost low bits");
                Inspect(path,photo,target,words);
            }
            else
            {
                var bitmap=PhotoFile.Bitmap(photo,photo.Original);
                Check(Pixels(transform.Preview(bitmap)).SequenceEqual(result),"Preview mismatch");
            }
        }
        var unsupported=PhotoFile.Load(Path.Combine(folder,"unsupported.png"));
        var editor=new Editor();
        editor.SetPhoto(new(unsupported),PhotoFile.Bitmap(unsupported,unsupported.Original),"unsupported");
        editor.PrepareColors(()=>[]);
        WaitFor(editor,editor.ColorsPending);
        Check(editor.Canvas.Colors==null && editor.ColorButton.Content.Equals("ICC !") &&
            editor.ColorButton.ToolTip.ToString()!.Contains("LUT"),"Missing source warning");
        editor.Close();
        Console.WriteLine($"Peak {System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64/1048576d:F1} MiB");
        foreach (var bytes in new byte[][] { [],new byte[132],File.ReadAllBytes(Path.Combine(folder,"invalid.icc")) })
        {
            try { RgbProfile.Parse(bytes); throw new Exception("Malformed ICC accepted"); }
            catch (InvalidDataException) {}
        }
    }

    static void WaitFor(Editor window,Task task)
    {
        var frame=new DispatcherFrame();
        task.ContinueWith(_=>window.Dispatcher.BeginInvoke(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    static void Inspect(string path,Photo photo,byte[] target,ushort[] source)
    {
        var window=new Editor();
        var panel=(System.Windows.FrameworkElement)window.Content;
        panel.Measure(new(1100,720));
        panel.Arrange(new(0,0,1100,720));
        void Wait(Task task) => WaitFor(window,task);
        void Click(Button button) => button.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        var line=new Trace([Cubic.Line(new(50,100),new(160,100))]);
        var state=new Session(photo).Bind(line).Edit(0,line.Transform(p=>p+new Point(0,4)));
        var snapshot=state.Pixels.ToArray();
        var original=PhotoFile.Bitmap(photo,photo.Original);
        window.SetPhoto(state,original,Path.GetFileName(path));
        window.Canvas.Preview=PhotoFile.Bitmap(photo,state.Pixels);
        window.MethodPicker.SelectedIndex=(int)Interpolation.Lanczos3;
        Click(window.ActualButton);
        window.PrepareColors(()=>[]);
        Wait(window.ColorsPending);
        Check(window.Canvas.Colors?.Warning!=null,"Missing monitor warning");
        window.PrepareColors(()=>throw new IOException("unavailable"));
        window.PrepareColors(()=>target);
        Wait(window.ColorsPending);
        Wait(window.InspectionPending);
        var colors=window.Canvas.Colors!;
        Check(colors.Warning==null && window.ColorButton.Content.Equals("ICC on"),"Stale monitor");
        window.PrepareColors(()=>target.ToArray());
        Wait(window.ColorsPending);
        Check(window.Canvas.Colors==colors,"Changed transform on reactivation");
        var detail=window.Canvas.Detail!;
        Check(Pixels(detail.Original).SequenceEqual(colors.Convert(source,photo.HasAlpha)),"Original");
        void Verify(BitmapSource bitmap,Interpolation method)
        {
            var corrected=FinalRenderer.RenderRegion(state.Map,source,0,0,photo.Width,photo.Height,
                method:method,antiAlias:true,alpha:photo.HasAlpha);
            Check(Pixels(bitmap).SequenceEqual(colors.Convert(corrected,photo.HasAlpha)),"Inspection "+method);
        }
        Verify(detail.Corrected,Interpolation.Lanczos3);
        Verify(detail.Baseline!,Interpolation.CatmullRom);
        PhotoExport.Save(state,path+".out.tif",default,_=>{});
        SessionFile.Save(path+".curvewarp",path,new(state,0));
        Click(window.ColorButton);
        Wait(window.InspectionPending);
        Check(window.Canvas.Colors==null && Pixels(window.Canvas.Detail!.Original)
            .SequenceEqual(PhotoExport.ToRgb8(source,default,photo.HasAlpha)),"ICC off");
        Check(snapshot.SequenceEqual(SessionFile.Open(path+".curvewarp").Restore(photo).State.Pixels.ToArray()),"Replay");
        PhotoExport.Save(state,path+".off.tif",default,_=>{});
        Check(snapshot.SequenceEqual(state.Pixels.ToArray()) && Pixels(original).SequenceEqual(photo.Original.ToArray()),"Mutation");
        window.ClearSession();
        window.Close();
    }
}
