using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using CurveWarp.Desktop;
using CurveWarp.Editing;
using CurveWarp.Geometry;
using Trace=CurveWarp.Editing.Trace;

static class Program
{
    static void Check(bool ok,string name)
    {
        if (!ok) throw new Exception(name);
    }

    static void Reject(Action action,string name)
    {
        try { action(); }
        catch (Exception e) when (e is ArgumentException or ArithmeticException)
        {
            Console.WriteLine($"{name} rejected: {e.Message}");
            return;
        }
        throw new Exception(name);
    }

    static void Queue()
    {
        var dispatcher=Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        var q=new PreviewQueue<int>();
        var seen=new List<int>();
        using var started=new ManualResetEventSlim();
        using var resume=new ManualResetEventSlim();
        void Fail(Exception ex)=>throw ex;
        q.Submit(t=>{ started.Set(); resume.Wait(); return 1; },seen.Add,Fail);
        Check(started.Wait(5000),"queue start");
        q.Submit(t=>throw new Exception("obsolete work"),seen.Add,Fail);
        q.Submit(t=>3,seen.Add,Fail);
        resume.Set();
        var frame=new DispatcherFrame();
        q.Drain.ContinueWith(_=>dispatcher.BeginInvoke(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
        q.Drain.GetAwaiter().GetResult();
        Check(seen.SequenceEqual([3]),"obsolete publication");
    }

    static void Controls()
    {
        Point p=new(157.125,19.7);
        var v=Viewport.Fit(new(800,600),new(641,479));
        var pivot=v.Screen(p);
        v=v.Zoom(pivot,3.72);
        Check((v.Image(pivot)-p).Length<1e-10,"zoom pivot");
        Check((v.Pan(p).Image(pivot+p)-p).Length<1e-10,"pan");
        Trace path=new([Cubic.Line(new(4,5),new(40,14)),Cubic.Line(new(40,14),new(76,23))]);
        var shifted=path.Move(new(0,3),new(1.5,-.5)).Move(new(1,1),new(2,3),true);
        var a=shifted.Parts[0];
        var b=shifted.Parts[1];
        Check(a.D==b.A && (a.C+b.B-a.D*2).Length<1e-10 && path.Parts[0].D==new Point(40,14),"joined anchors");
        Check((path.Straighten(Direction.BestFit).Parts[1].D-path.Parts[1].D).Length<1e-10,"fit");
        Check(path.Straighten(Direction.Vertical).Parts.All(c=>c.A.X==40 && c.D.X==40),"vertical");
        Reject(()=>new Trace([Cubic.Line(new(0,0),new(0,1))]).Straighten(Direction.Horizontal),"collapse");
    }

    static void OddRaster()
    {
        const int w=641,h=479,rw=321,rh=240;
        byte[] data=new byte[rw*rh*3];
        new Random(5).NextBytes(data);
        var photo=new Photo(w,h,rw,rh,data);
        data[0]^=1;
        Check(data[0]!=photo.Original[0],"source ownership");
        var start=new Session(photo);
        Trace bow=new([new(new(40,98),new(220,104),new(400,104),new(580,98))]);
        Trace guard=new([Cubic.Line(new(0,249.5),new(w,249.5))]);
        var bound=start.Bind(guard,true).Bind(bow);
        Check(bound.Map.Identity && bound.Pixels.SequenceEqual(photo.Original),"bind identity");
        var target=bow.Straighten(Direction.Horizontal);
        var edit=bound.Edit(1,target);
        Check(edit.ErrorBound<=.05 && !edit.Pixels.SequenceEqual(photo.Original),"odd image");
        for (int i=0;i<=1000;i++)
        {
            Point p=new(w*i/1000.0,249.5);
            Check((edit.Map.Forward(p)-p).Length<1e-7,"continuous protection");
        }
        for (int y=0;y<rh;y+=7)
        for (int x=0;x<rw;x+=5)
        {
            Point p=edit.Map.Inverse(new((x+.5)*w/rw,(y+.5)*h/rh));
            double u=Math.Clamp(p.X*rw/w-.5,0,rw-1),v=Math.Clamp(p.Y*rh/h-.5,0,rh-1);
            for (int k=0;k<3;k++)
            {
                double sum=0;
                for (int j=0;j<2;j++)
                for (int i=0;i<2;i++)
                {
                    int ix=(int)u+i,iy=(int)v+j;
                    if (ix<rw && iy<rh) sum+=photo.Original[(iy*rw+ix)*3+k]*(1-Math.Abs(u-ix))*(1-Math.Abs(v-iy));
                }
                Check(Math.Abs(sum-edit.Pixels[(y*rw+x)*3+k])<=.5000001,"scaled inverse sample");
            }
        }
        Trace second=new([Cubic.Line(new(70,366),new(570,366))]);
        var added=edit.Bind(second);
        Check(added.Map==edit.Map && added.Pixels.SequenceEqual(edit.Pixels),"preview bind");
        var both=added.Edit(2,second.Transform(p=>p+new Point(0,2)));
        Check((both.Map.Forward(both.Source(1,0,.5))-target.Parts[0].At(.5)).Length<=.05,"joint target");
        Reject(()=>both.Edit(1,target.Transform(p=>p+new Point(0,400))),"fold");
        var conflict=bound.Bind(bow);
        Reject(()=>conflict.Edit(1,target),"conflict");
        Check(bound.Map.Identity && edit.Map==added.Map,"fork isolation");
        using var stop=new CancellationTokenSource();
        stop.Cancel();
        try { both.Edit(1,target,stop.Token); throw new Exception("cancel ignored"); }
        catch (OperationCanceledException) {}
    }

    static void PhotoTrial(string path,string output)
    {
        var watch=Stopwatch.StartNew();
        var p=PhotoFile.Load(path);
        Console.WriteLine($"Decode {watch.Elapsed.TotalMilliseconds:F1} ms");
        Trace Bow(double level,double sign)
        {
            Point At(double x)=>new(x,level+sign*12*Math.Sin(Math.PI*x/512));
            Point Tangent(double x)=>new(64/3.0,sign*Math.PI/2*Math.Cos(Math.PI*x/512));
            return new([..Enumerable.Range(0,8).Select(i=>
            {
                int x=64*i;
                return new Cubic(At(x),At(x)+Tangent(x),At(x+64)-Tangent(x+64),At(x+64));
            })]);
        }
        var a=Bow(128,1);
        var b=Bow(384,-1);
        var s=new Session(p).Bind(new([Cubic.Line(new(0,256),new(512,256))]),true).Bind(a).Bind(b);
        var top=a.Transform(q=>new(q.X,128));
        var bottom=b.Transform(q=>new(q.X,384));
        watch.Restart();
        var first=s.Edit(1,top);
        var joint=first.Edit(2,bottom);
        Console.WriteLine($"First two edits {watch.Elapsed.TotalMilliseconds:F1} ms");
        var reverse=s.Edit(2,bottom).Edit(1,top);
        Check(reverse.Pixels.SequenceEqual(joint.Pixels),"order independence");
        var times=new List<double>();
        var current=joint;
        for (int i=20;i>=0;i--)
        {
            var request=b.Transform(q=>new(q.X,384+(q.Y-384)*i/20));
            watch.Restart();
            current=current.Edit(2,request);
            PhotoFile.Bitmap(p,current.Pixels);
            times.Add(watch.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        Check(current.Preparations==1 && current.Pixels.SequenceEqual(joint.Pixels),"cache and repeat");
        Console.WriteLine($"Edit + bitmap median {times[10]:F2} p95 {times[19]:F2} ms, bound {current.ErrorBound:F6} px");
        using var file=new FileStream(output,FileMode.CreateNew);
        file.Write(current.Pixels);
    }

    [STAThread]
    static void Main(string[] args)
    {
        Controls();
        Queue();
        OddRaster();
        if (args.Length>0)
        {
            PhotoTrial(args[0],args[1]);
            var large=Task.Run(()=>PhotoFile.Load(args[2])).GetAwaiter().GetResult();
            Check(large.Width==1537 && large.RasterWidth==1024 &&
                large.EncodedOriginal.AsSpan().SequenceEqual(File.ReadAllBytes(args[2])),"JPEG snapshot and scaling");
            WindowTrial(large,Path.ChangeExtension(args[1],"png"));
        }
        var editor=new Editor();
        editor.Measure(new(1100,720));
        editor.Arrange(new(0,0,1100,720));
        editor.Close();
        Console.WriteLine($"Editor checks passed, peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
    }

    static void WindowTrial(Photo photo,string output)
    {
        var window=new Editor();
        var panel=(System.Windows.FrameworkElement)window.Content;
        panel.Measure(new(1100,720));
        panel.Arrange(new(0,0,1100,720));
        var original=PhotoFile.Bitmap(photo,photo.Original);
        window.SetPhoto(new(photo),original,"large.jpg");
        void Drain()
        {
            var dispatcher=window.Dispatcher;
            var frame=new DispatcherFrame();
            var task=window.Pending;
            task.ContinueWith(_=>dispatcher.BeginInvoke(()=>frame.Continue=false));
            Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
            Check(!window.Canvas.Invalid,window.Status.Text);
        }
        void Press(Button button)
        {
            Check(button.IsEnabled,"disabled "+button.Content);
            button.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            Drain();
        }
        window.AddAnchor(new(145.5,350.1));
        window.AddAnchor(new(1377.3,364.2));
        Press(window.Finish);
        window.Canvas.Draft=window.Canvas.Draft!.Move(new(0,1),new(0,-35)).Move(new(0,2),new(0,-35));
        Press(window.BindButton);
        Check(window.Canvas.Preview==original,"display identity");
        var timer=Stopwatch.StartNew();
        Press((Button)window.Directions.Children[0]);
        Check(window.Canvas.Preview!=original,"display edit");
        Console.WriteLine($"JPEG first WPF command {timer.Elapsed.TotalMilliseconds:F1} ms");
        var accepted=window.Canvas.State!;
        var target=accepted.Features[0].Path;
        var latest=target.Transform(p=>p+new Point(0,2));
        window.Request(target.Transform(p=>p+new Point(0,1000)));
        window.Request(latest);
        Drain();
        Check(window.Canvas.State!.Features[0].Path==latest,"latest target wins");
        Press(window.Undo);
        Check(window.Canvas.State==accepted,"undo target");
        window.Request(latest);
        Press(window.Discard);
        Check(window.Canvas.State==accepted,"cancel pending command");
        window.Request(target.Transform(p=>p+new Point(0,1000)));
        var invalid=window.Pending;
        var wait=new DispatcherFrame();
        invalid.ContinueWith(_=>window.Dispatcher.BeginInvoke(()=>wait.Continue=false));
        Dispatcher.PushFrame(wait);
        invalid.GetAwaiter().GetResult();
        Check(window.Canvas.Invalid && window.Canvas.State==accepted,"invalid draft retains preview");
        Press(window.Discard);
        panel.UpdateLayout();
        var bitmap=new RenderTargetBitmap(1100,720,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(panel);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file=new FileStream(output,FileMode.CreateNew);
        encoder.Save(file);
        window.Close();
    }
}
