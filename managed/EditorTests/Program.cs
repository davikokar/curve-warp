using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using Key=System.Windows.Input.Key;
using Mod=System.Windows.Input.ModifierKeys;
using MouseButton=System.Windows.Input.MouseButton;
using Cursors=System.Windows.Input.Cursors;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using CurveWarp.Desktop;
using CurveWarp.Editing;
using CurveWarp.Geometry;
using CurveWarp.Imaging;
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
        Trace uneven=new([Cubic.Line(new(0,0),new(30,0)),Cubic.Line(new(30,0),new(90,0))]);
        var linked=uneven.MoveLinked(new(1,1),new(2,6));
        Check(linked.Parts[0].C==new Point(19,-3) && linked.Parts[1].B==new Point(52,6),"unequal arms");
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
        var beforeMove=start.Bind(bow).Bind(second,true);
        var beforeResult=beforeMove.Edit(0,target);
        Check((beforeResult.Map.Forward(new(350,366))-new Point(350,366)).Length<1e-7,
            "protect between binding and first edit");
        var held=edit.Bind(second,true);
        Check(held.Map==edit.Map && held.Pixels.SequenceEqual(edit.Pixels),"protect without a jump");
        Check((held.Source(2,0,.5)-second.Parts[0].At(.5)).Length>1e-5,"already deformed feature");
        Reject(()=>held.Edit(2,target),"read-only protection");
        var locked=edit.Bind(target,true);
        Reject(()=>locked.Edit(1,target.Transform(p=>p+new Point(0,2))),"protected conflict");
        Check(locked.Map==edit.Map && locked.Pixels.SequenceEqual(edit.Pixels),"protected conflict retained frame");
        var later=held.Edit(1,target.Transform(p=>p+new Point(0,3)));
        Check(!later.Pixels.SequenceEqual(held.Pixels),"edit beside preview protection");
        for (int i=0;i<=1000;i++)
        {
            var p=second.Parts[0].At(i/1000.0);
            Check((later.Map.Forward(edit.Map.Inverse(p))-p).Length<1e-7,"hold preview line");
            var q=new Point(w*i/1000.0,249.5);
            Check((later.Map.Forward(q)-q).Length<1e-7,"keep initial protection");
        }
        var curved=second.Move(new(0,1),new(0,-15));
        var fixedBow=edit.Bind(curved,true).Edit(1,target.Transform(p=>p+new Point(0,3)));
        for (int i=0;i<=1000;i++)
        {
            var p=curved.Parts[0].At(i/1000.0);
            Check((fixedBow.Map.Forward(edit.Map.Inverse(p))-p).Length<=.002,"hold preview cubic");
        }
        var added=edit.Bind(second);
        Check(added.Map==edit.Map && added.Pixels.SequenceEqual(edit.Pixels),"preview bind");
        var both=added.Edit(2,second.Transform(p=>p+new Point(0,2)));
        foreach (var snapshot in new[]{bound,edit,held,later,fixedBow,added,both})
            snapshot.ValidateFinal();
        Check((both.Map.Forward(both.Source(1,0,.5))-target.Parts[0].At(.5)).Length<=.05,"joint target");
        Reject(()=>both.Edit(1,target.Transform(p=>p+new Point(0,400)),allowApproximation:false),"fold");
        var conflict=bound.Bind(bow);
        try { conflict.Edit(1,target,allowApproximation:false); throw new Exception("Conflict accepted"); }
        catch (CurveWarp.Deformation.ConstraintConflictException ex)
        {
            Check(Guidance.Edit(ex,true).Contains("Curves 2, 3"),"identify coincident curves");
        }
        Check(Guidance.Failure(Work.Apply,new IOException("pipe")).Contains("reopen") &&
            Guidance.Failure(Work.Export,new UnauthorizedAccessException()).Contains("write") &&
            Guidance.Monitor(new IOException("profile"),true).Contains("sRGB") &&
            Guidance.Failure(Work.Save,new OutOfMemoryException()).Contains("Close other"),"recovery actions");
        Reject(()=>conflict.Edit(1,target),"preview conflict");
        Reject(()=>both.Edit(1,target.Transform(p=>p+new Point(0,400))),"preview fold");
        var precise=bound.Edit(1,target,allowApproximation:false);
        Check(!precise.Approximate && precise.Pixels.SequenceEqual(edit.Pixels),"strict result preserved");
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
        var input=p.Original.ToArray();
        foreach (var method in Enum.GetValues<Interpolation>())
        {
            var rendered=FinalRenderer.Render(joint.Map,input,method:method);
            File.WriteAllBytes(output+"."+method,rendered);
            var timings=new List<double>();
            for (int run=0;run<7;run++)
            {
                watch.Restart();
                var repeat=FinalRenderer.Render(joint.Map,input,method:method);
                timings.Add(watch.Elapsed.TotalMilliseconds);
                Check(rendered.SequenceEqual(repeat),"deterministic interpolation");
            }
            Console.WriteLine($"{method} median {timings.Order().ElementAt(3):F2} ms, peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
        }
    }

    static void BendTrial()
    {
        var watch=Stopwatch.StartNew();
        var photo=new Photo(6000,4000,1024,683,new byte[1024*683*3]);
        int strict=0,approximate=0,folds=0,strong=0;
        foreach (int n in new[]{1,3,5})
        foreach (int rise in new[]{0,330})
        {
            Point Anchor(int i)=>new(650+4500.0*i/n,1710+rise*Math.Sin(Math.PI*i/n)+114*i);
            Trace trace=new([..Enumerable.Range(0,n).Select(i=>Cubic.Line(Anchor(i),Anchor(i+1)))]);
            var state=new Session(photo).Bind(trace);
            if (n==3 && rise==330)
            {
                var target=trace.MoveLinked(new(1,1),new(0,10));
                var elapsed=Stopwatch.StartNew();
                var cold=state.Edit(0,target);
                double coldMs=elapsed.Elapsed.TotalMilliseconds;
                elapsed.Restart();
                var ready=state.PrepareEdit();
                double prepareMs=elapsed.Elapsed.TotalMilliseconds;
                elapsed.Restart();
                var warm=ready.Edit(0,target);
                Console.WriteLine($"6000x4000 cold {coldMs:F1} ms, prepare {prepareMs:F1} ms, prepared edit {elapsed.Elapsed.TotalMilliseconds:F1} ms");
                Check(ready.Map==state.Map && ready.Preparations==1 && warm.Preparations==1 &&
                    Enumerable.Range(0,100).All(i=>warm.Map.Forward(new(60*i,2000))==
                        cold.Map.Forward(new(60*i,2000))),"prepared bend equivalence");
            }
            foreach (int dy in new[]{10,30,60,120,240,480,960,1440,1920})
            {
                var target=trace.MoveLinked(new(n/2,1),new(0,dy));
                try
                {
                    state=state.Edit(0,target);
                }
                catch (ArithmeticException e) when (e.Message.StartsWith("Foldover"))
                {
                    folds++;
                    continue;
                }
                state.ValidateFinal();
                if (state.Approximate) approximate++; else strict++;
                if (state.Map.MinimumAreaRatio<.25 || state.Map.MaximumAreaRatio>4) strong++;
                Check(state.ErrorBound<=state.PreviewLimit && state.Preparations==1,"fixed bend domain");
                for (int j=0;j<n;j++)
                for (int k=0;k<=1000;k++)
                {
                    double t=k/1000.0;
                    var difference=state.Map.Forward(trace.Parts[j].At(t))-target.Parts[j].At(t);
                    Check(difference.Length<=state.ErrorBound+1e-8,"large bend correspondence");
                }
            }
        }
        Console.WriteLine($"54 bends: {strict} strict, {approximate} approximate, {folds} folds, {strong} strong accepted. "+
            $"{watch.Elapsed.TotalSeconds:F2} s, peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
        Check(strict+approximate==52 && folds==2 && strong>0,"large bend sweep");
    }

    static void Influence()
    {
        var bytes=new byte[500*500*3];
        new Random(981).NextBytes(bytes);
        var photo=new Photo(500,500,500,500,bytes);
        var line=new Trace([Cubic.Line(new(150,200),new(350,200))]);
        var moved=line.Transform(p=>p+new Point(0,5));
        var bound=new Session(photo).Bind(line);
        var local=bound.SetRadius(0,100);
        var state=local.Edit(0,moved);
        Check(local.Map.Identity && state.Preparations==local.Preparations,"radius preparation reuse");
        double max=0;
        for (int j=0;j<=4;j++)
        {
            double t=j*.25;
            foreach (var p in new Point[]{new(250,200+100*t),new(150-100*t,200),new(350+60*t,200+80*t)})
            {
                var d=state.Map.Forward(p)-p;
                max=Math.Max(max,(d-new Point(0,5*(1-3*t*t+2*t*t*t))).Length);
            }
        }
        Console.WriteLine($"Smooth radius 100, 5 px translation, profile and cap max error {max:F6} px");
        Check(max<=.1,"smooth falloff profile");
        state.ValidateFinal();
        var finals=Enum.GetValues<Interpolation>().Select(method=>
        {
            Check(FinalRenderer.Render(local.Map,bytes,method:method).SequenceEqual(bytes),"exact identity");
            return FinalRenderer.Render(state.Map,bytes,method:method);
        }).ToArray();
        var final=finals[0];
        foreach (var snapshot in new[]{local,state})
        {
            var region=CurveWarp.Imaging.FinalRenderer.RenderRegion(snapshot.Map,bytes,73,97,427,403);
            for (int y=0;y<403;y++)
                Check(region.AsSpan(y*427*3,427*3).SequenceEqual((snapshot.Map.Identity ? bytes : final)
                    .AsSpan(((97+y)*500+73)*3,427*3)),"odd region through bottom right");
        }
        Reject(()=>CurveWarp.Imaging.FinalRenderer.RenderRegion(state.Map,bytes,499,0,2,1),"outside region");
        for (int y=0;y<500;y++)
        for (int x=0;x<500;x++)
        {
            var p=new Point(x+.5,y+.5);
            if ((p-new Point(Math.Clamp(p.X,150,350),200)).Length<100) continue;
            int offset=3*(500*y+x);
            foreach (var image in finals)
                Check(image.AsSpan(offset,3).SequenceEqual(bytes.AsSpan(offset,3)),"unchanged final exterior");
            Check(state.Pixels.Slice(offset,3).SequenceEqual(bytes.AsSpan(offset,3)),"unchanged exterior");
        }
        Check(state.SetRadius(0,null).Pixels.SequenceEqual(bound.Edit(0,moved).Pixels),"restore unrestricted");
        Reject(()=>state.SetRadius(0,double.NaN),"nonfinite radius");
        Reject(()=>state.SetRadius(0,0),"zero radius");
        Reject(()=>state.SetRadius(0,1),"infeasible radius");
        var other=line.Transform(p=>p+new Point(0,75));
        var lowered=other.Transform(p=>p+new Point(0,-3));
        var pair=bound.Bind(other).SetRadius(0,100).SetRadius(1,80);
        var both=pair.Edit(0,moved).Edit(1,lowered);
        var reverse=pair.Edit(1,lowered).Edit(0,moved);
        Check(both.Pixels.SequenceEqual(reverse.Pixels),"overlap edit order");
        var reordered=new Session(photo).Bind(other).Bind(line).SetRadius(0,80).SetRadius(1,100)
            .Edit(0,lowered).Edit(1,moved);
        Check(both.Pixels.SequenceEqual(reordered.Pixels),"overlap binding order");
        var distant=line.Transform(p=>p+new Point(0,200));
        var apart=bound.Bind(distant).SetRadius(0,70).SetRadius(1,70).Edit(0,moved);
        var also=apart.Edit(1,distant.Transform(p=>p+new Point(0,3)));
        Check(apart.Pixels[..(500*300*3)].SequenceEqual(also.Pixels[..(500*300*3)]),"distant independence");
        var mixed=bound.Bind(other).SetRadius(0,100).Edit(0,moved).Edit(1,lowered);
        Check((mixed.Map.Forward(other.Parts[0].At(.5))-lowered.Parts[0].At(.5)).Length<.05,"mixed influence");
        using var stop=new CancellationTokenSource();
        stop.Cancel();
        try { both.SetRadius(1,70,stop.Token); throw new Exception("radius cancellation"); }
        catch (OperationCanceledException) {}
        Check(both.Features[1].Radius==80 && both.Pixels.SequenceEqual(reverse.Pixels),"cancelled radius retained");
        for (int i=0;i<=1000;i++)
        {
            double t=i/1000.0;
            Check((both.Map.Forward(line.Parts[0].At(t))-moved.Parts[0].At(t)).Length<=.05 &&
                (both.Map.Forward(other.Parts[0].At(t))-lowered.Parts[0].At(t)).Length<=.05,"overlap targets");
        }
        var held=state.Bind(other,true);
        Check(held.Map==state.Map && held.Pixels.SequenceEqual(state.Pixels),"local capture unchanged");
        var changed=held.Edit(0,moved.Transform(p=>p+new Point(0,1)));
        Check((changed.Map.Forward(held.Source(1,0,.5))-other.Parts[0].At(.5)).Length<1e-7,"local guard");
        var curved=new Trace([new Cubic(new(50,300),new(180,350),new(315,315),new(450,270))]);
        var a=curved.Parts[0].At(.19);
        var b=curved.Parts[0].At(.82);
        var straight=curved.Through(a,b);
        Check((straight.Parts[0].At(.19)-a).Length<1e-9 && (straight.Parts[0].At(.82)-b).Length<1e-9,
            "two references preserved");
        Reject(()=>curved.Through(a,a),"coincident references");
        Reject(()=>curved.Through(new(0,0),new(0,1)),"reference reversal");
    }

    static void CurveManagement()
    {
        var data=new byte[321*240*3];
        new Random(8).NextBytes(data);
        var start=new Session(new Photo(641,479,321,240,data));
        var line=new Trace([Cubic.Line(new(65,125),new(565,125))]);
        var lifted=line.Transform(p=>p+new Point(0,6));
        var bound=start.Bind(line).Edit(0,lifted);
        var hidden=bound.ToggleVisibility(0);
        Check(hidden.Map==bound.Map && hidden.Pixels.SequenceEqual(bound.Pixels),"hide preserves pixels");
        Reject(()=>hidden.Edit(0,line),"hidden curve");
        var reset=bound.Reset(0);
        Check(reset.Map.Identity && reset.Pixels.SequenceEqual(data) && reset.Features.Length==1,"reset bound");
        Check(reset.Reset(0)==reset,"repeat reset is a no-op");
        Check(reset.Edit(0,lifted).Pixels.SequenceEqual(bound.Pixels),"edit after reset");
        const double cut=.37;
        var split=bound.Insert(0,0,cut);
        var divided=split.Features[0].Path;
        Check(split.Map==bound.Map && split.Pixels.SequenceEqual(bound.Pixels),"insert without solve");
        Check(split.Edit(0,divided.ConvertJoin(1,Tangent.Corner)).Map==split.Map,"mode only retains map");
        var nearest=lifted.Nearest(lifted.Parts[0].At(cut));
        Check(nearest.Part==0 && Math.Abs(nearest.T-cut)<1e-7,"insert near pointer");
        var merged=divided.Remove(1);
        var shifted=split.Edit(0,divided.Transform(p=>p+new Point(0,1)));
        var joined=split.Edit(0,merged);
        for (int j=0;j<=1000;j++)
        {
            double t=j/1000.0;
            int part=t<=cut?0:1;
            double u=part==0?t/cut:(t-cut)/(1-cut);
            var source=split.Source(0,part,u);
            Check((source-line.Parts[0].At(t)).Length<1e-9,"insert correspondence");
            Check((shifted.Map.Forward(source)-source-new Point(0,7)).Length<.05,"edit split curve");
            Check((joined.Map.Forward(source)-lifted.Parts[0].At(t)).Length<.05,"merge split curve");
        }
        var pairs=new Trace([Cubic.Line(new(65,125),new(315,125)),Cubic.Line(new(315,125),new(565,125))]);
        var reduced=start.Bind(pairs).Edit(0,pairs.Remove(1).Transform(p=>p+new Point(0,3)));
        Check((reduced.Source(0,0,.75)-line.Parts[0].At(.75)).Length<1e-8,"preserve source across join");
        Reject(()=>line.Remove(0),"last segment");
        var corner=divided.ConvertJoin(1,Tangent.Corner).DragControl(new(1,1),new(0,5),true,false,false);
        Check(corner.Parts[0]==divided.Parts[0],"corner arms independent");
        var smooth=corner.ConvertJoin(1,Tangent.Smooth).DragControl(new(1,1),new(12,6),false,false,false);
        var left=smooth.Parts[0].C-smooth.Parts[0].D;
        var right=smooth.Parts[1].B-smooth.Parts[1].A;
        Check((left+right*(left.Length/right.Length)).Length<1e-8 &&
            Math.Abs(left.Length-(divided.Parts[0].C-divided.Parts[0].D).Length)<1e-8,"smooth arm length");
        var symmetric=smooth.ConvertJoin(1,Tangent.Symmetric).DragControl(new(0,2),new(1,5),true,false,false);
        Check((symmetric.Parts[0].C+symmetric.Parts[1].B-symmetric.Parts[0].D*2).Length<1e-8,"symmetric arms");

        var lower=new Trace([Cubic.Line(new(90,330),new(530,330))]);
        var twice=bound.Bind(lower);
        var captured=twice.Source(1,0,.5);
        Check((captured-lower.Parts[0].At(.5)).Length>.01,"nonidentity bind");
        var stationary=twice.Reset(1);
        var deleted=twice.Delete(0);
        for (int j=0;j<=1000;j++)
        {
            double t=j/1000.0;
            var source=twice.Source(1,0,t);
            Check((stationary.Map.Forward(source)-source).Length<=.05,"reset to original inverse");
            Check(deleted.Source(0,0,t)==source && (deleted.Map.Forward(source)-lower.Parts[0].At(t)).Length<=.05,
                "delete preserves later binding");
        }
        var guard=bound.Protect(0);
        Check(guard.Features[0].Protected && guard.Map==bound.Map && guard.Pixels.SequenceEqual(bound.Pixels),
            "convert without jump");
        var unlocked=guard.Unlock(0);
        Check(unlocked.Map==bound.Map && unlocked.Source(0,0,.5)==bound.Source(0,0,.5) &&
            unlocked.Reset(0).Map.Identity,"unlock preserves original binding and reset");
        unlocked.ValidateFinal();
        var guarded=guard.Bind(lower).Edit(1,lower.Transform(p=>p+new Point(0,-3)));
        Check((guarded.Map.Forward(guard.Source(0,0,.5))-lifted.Parts[0].At(.5)).Length<1e-7,
            "converted protection held");
        Check(guarded.Delete(1).Map.Identity==false,"late protection survives moving curve removal");
        var unlockedLater=guarded.Unlock(0);
        Check(unlockedLater.Map==guarded.Map && unlockedLater.Pixels.SequenceEqual(guarded.Pixels),
            "unlock after another target moved");
        unlockedLater.ValidateFinal();
        var early=start.Bind(lower,true).Bind(line).Edit(1,lifted);
        var editable=early.Unlock(0);
        Check(editable.Map==early.Map && editable.Features[1]==early.Features[1],"unlock initial protection in place");
        var movedGuard=editable.Edit(0,lower.Transform(p=>p+new Point(0,2)));
        movedGuard.ValidateFinal();
        Check((movedGuard.Map.Forward(editable.Source(0,0,.5))-new Point(310,332)).Length<.1,
            "formerly pinned curve moves after unlock");
        var released=early.Delete(0);
        Check((released.Map.Forward(lower.Parts[0].At(.5))-lower.Parts[0].At(.5)).Length>.01,
            "early protection released");
        Check(released.Delete(0).Pixels.SequenceEqual(data),"delete all restores original");
        var curved=new Trace([new Cubic(new(75,250),new(230,256),new(380,256),new(510,250))]);
        var multiple=start.Bind(curved,true).Bind(lower,true).Bind(line).Edit(2,lifted);
        var oneGuard=multiple.Delete(0);
        for (int j=0;j<=100;j++)
        {
            var p=lower.Parts[0].At(j/100.0);
            Check((oneGuard.Map.Forward(p)-p).Length<1e-7,"surviving early guard");
        }
        Check(oneGuard.Delete(0).Features.Length==1,"delete consecutive early guards");
        using var stop=new CancellationTokenSource();
        stop.Cancel();
        try { twice.Delete(0,stop.Token); throw new Exception("delete cancellation"); }
        catch (OperationCanceledException) {}
        Check(twice.Map==bound.Map && start.Photo.Original.SequenceEqual(data),"management source ownership");
        Console.WriteLine("Curve management checks passed.");
    }

    static void SessionFiles(string directory)
    {
        var pixels=new byte[321*240*3];
        new Random(187).NextBytes(pixels);
        var photo=new Photo(641,479,321,240,pixels);
        Trace Line(double y)=>new([Cubic.Line(new(65,y),new(565,y))]);
        var state=new Session(photo).Bind(Line(390),true).Bind(Line(125)).Edit(1,Line(128))
            .Edit(1,Line(129)).Edit(1,Line(130)).Bind(Line(310)).Bind(Line(235),true)
            .Delete(0).Insert(0,0,.37);
        state=state.Edit(0,state.Features[0].Path.ConvertJoin(1,Tangent.Corner))
            .SetRadius(0,170).ToggleVisibility(2);
        var path=Path.Combine(directory,"geometry.curvewarp");
        var draft=Line(410).Insert(0,.32);
        var doc=new SessionDocument(state,-1,draft,draft.Parts[0].A,Grid:true,Sources:true);
        var watch=Stopwatch.StartNew();
        SessionFile.Save(path,@"private\photo.jpg",doc);
        double save=watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        var archive=SessionFile.Open(path);
        var opened=archive.Restore(photo);
        var result=opened.State;
        Console.WriteLine($"Session {new FileInfo(path).Length} bytes, save and verify {save:F1} ms, reopen {watch.Elapsed.TotalMilliseconds:F1} ms");
        Check(archive.OriginalName=="photo.jpg" && result.Pixels.SequenceEqual(state.Pixels) &&
            EditHistory.Same(opened.Draft,draft) && opened.Grid && opened.Sources,"document round trip");
        for (int i=0;i<state.Features.Length;i++)
        {
            var a=state.Features[i];
            var b=result.Features[i];
            Check(a.Id==b.Id && a.Visible==b.Visible && a.Protected==b.Protected && a.Radius==b.Radius &&
                EditHistory.Same(a.Path,b.Path) && EditHistory.Same(a.SourcePath,b.SourcePath),"session feature");
            for (int k=0;k<a.Path.Parts.Length;k++)
            for (int j=0;j<=1000;j++)
                Check(state.Source(i,k,j/1000.0)==result.Source(i,k,j/1000.0),"restored correspondence");
        }
        var edit=state.Features[0].Path.Transform(p=>p+new Point(0,1));
        Check(state.Edit(0,edit).Pixels.SequenceEqual(result.Edit(0,edit).Pixels),"continue editing after load");
        var converted=result.Reset(1).Protect(0);
        SessionFile.Save(path,"photo.jpg",new(converted,1),replace:true);
        var again=SessionFile.Open(path).Restore(photo);
        Check(again.Selected==1 && again.State.Features[0].Protected &&
            again.State.Pixels.SequenceEqual(converted.Pixels),"replace with conversion and reset");
        var unlockPath=Path.Combine(directory,"unlocked.curvewarp");
        var unlocked=again.State.Unlock(0);
        SessionFile.Save(unlockPath,"photo.jpg",new(unlocked,1));
        var replay=SessionFile.Open(unlockPath).Restore(photo).State;
        Check(!replay.Features[0].Protected && replay.Features[0].Radius==170 &&
            EditHistory.Same(replay.Features[0].Path,result.Features[0].Path) &&
            replay.Pixels.SequenceEqual(converted.Pixels),"unlock replay preserves influence and inserted anchors");
        var named=unlocked.Rename(0,"Façade").Protect(0).Rename(0,"Façade 北").Unlock(0);
        var namedPath=Path.Combine(directory,"names.curvewarp");
        var draftPath=named.Features[1].Path;
        SessionFile.Save(namedPath,"photo.jpg",new(named,Draft:draftPath,First:draftPath.Parts[0].A,DraftName:"Draft"));
        var names=SessionFile.Open(namedPath).Restore(photo);
        Check(names.State.Features[0].Name=="Façade 北" && names.State.Features[1].Name==null &&
            names.DraftName=="Draft" && names.State.Pixels.SequenceEqual(unlocked.Pixels),"named session replay");
        var previous=File.ReadAllBytes(path);
        void Invalid(Action action,string label)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new Exception(label);
        }
        Invalid(()=>SessionFile.Save(path,"photo.jpg",new(state,200),replace:true),"invalid selection");
        Invalid(()=>SessionFile.Save(path,"photo.jpg",new(state,Method:(Interpolation)99),replace:true),"invalid sampling");
        Invalid(()=>SessionFile.Save(path,"photo.jpg",new(state,Draft:draft),replace:true),"incomplete draft");
        using var stop=new CancellationTokenSource();
        stop.Cancel();
        try { SessionFile.Save(path,"photo.jpg",doc,stop.Token,true); throw new Exception("cancelled save"); }
        catch (OperationCanceledException) {}
        Check(File.ReadAllBytes(path).SequenceEqual(previous),"previous valid archive preserved");
        pixels[0]^=1;
        Invalid(()=>archive.Restore(new Photo(641,479,321,240,pixels)),"wrong photo with same size");
        Invalid(()=>archive.Restore(new Photo(640,479,321,240,photo.Original)),"wrong dimensions");
        using var zip=ZipFile.OpenRead(path);
        Check(zip.Entries.Count==2,"no embedded photo");
        JsonNode Read(string name)
        {
            using var input=zip.GetEntry(name)!.Open();
            return JsonNode.Parse(input)!;
        }
        void Corrupt(string label,Action<JsonNode,JsonNode> change,bool extra=false)
        {
            var header=Read("manifest.json");
            var curves=Read("curves.json");
            change(header,curves["Editor"]!);
            var bad=Path.Combine(directory,label+".curvewarp");
            using (var output=ZipFile.Open(bad,ZipArchiveMode.Create))
            {
                var data=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(curves);
                header["DataHash"]=Convert.ToHexString(SHA256.HashData(data));
                using (var entry=output.CreateEntry("manifest.json").Open())
                    System.Text.Json.JsonSerializer.Serialize(entry,header);
                using (var entry=output.CreateEntry("curves.json").Open()) entry.Write(data);
                if (extra) output.CreateEntry("../unexpected");
            }
            Invalid(()=>SessionFile.Open(bad).Restore(photo),label);
        }
        Corrupt("future",(h,c)=>h["Version"]=77);
        Corrupt("invalid-id",(h,c)=>c["Geometry"]![0]!["Id"]=7);
        Corrupt("unsafe-entry",(h,c)=>{},true);
        Corrupt("wrong-result",(h,c)=>h["PreviewHash"]=new string('0',64));
        Corrupt("unknown",(h,c)=>c["Instruction"]="unexpected");
        Corrupt("bad-number",(h,c)=>c["Geometry"]![0]!["Trace"]!["Parts"]![0]!["A"]!["X"]="NaN");
        Corrupt("missing-coordinate",(h,c)=>c["Geometry"]![0]!["Trace"]!["Parts"]![0]!["A"]!.AsObject().Remove("X"));
        Corrupt("wrong-visibility",(h,c)=>c["Invisible"]=new JsonArray());
        Console.WriteLine("Session archive checks passed.");
    }

    static void History()
    {
        var history=new EditHistory();
        var bytes=new byte[512*512*3];
        new Random(867).NextBytes(bytes);
        var photo=new Photo(512,512,512,512,bytes);
        var state=new Session(photo);
        var path=new Trace([Cubic.Line(new(70,180),new(420,180))]);
        var hashes=new List<byte[]> { SHA256.HashData(bytes) };
        var elapsed=new List<double>();
        void Commit(Session next)
        {
            history.Record(new(state.Capture(),state.Features.Length-1),new(next.Capture(),0));
            state=next;
            hashes.Add(SHA256.HashData(state.Pixels));
        }
        Commit(state.Bind(path));
        for (int i=1;i<50;i++) Commit(state.Edit(0,path.Transform(p=>p+new Point(0,i*.2))));
        void Restore(bool redo,int expected)
        {
            var timer=Stopwatch.StartNew();
            var item=history.Move(redo);
            state=item.Session.Restore(state);
            history.Confirm();
            elapsed.Add(timer.Elapsed.TotalMilliseconds);
            Check(state.Photo==photo && SHA256.HashData(state.Pixels).SequenceEqual(hashes[expected]),
                "history pixels "+expected);
            if (expected>0)
                Check(state.Source(0,0,.5)==path.Parts[0].At(.5) &&
                    state.Features[0].Path.Parts[0].A==new Point(70,180+(expected-1)*.2),"history geometry");
        }
        for (int i=49;i>=0;i--) Restore(false,i);
        Check(!history.CanUndo && state.Features.IsEmpty && state.Pixels.SequenceEqual(bytes),"empty history");
        for (int i=1;i<=50;i++) Restore(true,i);
        Check(!history.CanRedo && photo.Original.SequenceEqual(bytes),"original unchanged");
        Commit(state.Edit(0,path));
        for (int i=50;i>0;i--) Restore(false,i);
        Check(!history.CanUndo && history.CanRedo,"evict oldest");
        using var stop=new CancellationTokenSource();
        stop.Cancel();
        try { history.Move(true).Session.Restore(state,stop.Token); throw new Exception("restore not cancelled"); }
        catch (OperationCanceledException) { history.Cancel(); }
        Check(!history.CanUndo && history.CanRedo,"cancelled cursor");
        Restore(true,2);
        history.Record(new(state.Capture(),0),new(state.Capture(),-1));
        Check(history.CanRedo,"selection preserves redo");
        Commit(state.Edit(0,path));
        Check(!history.CanRedo,"branch clears redo");
        elapsed.Sort();
        Console.WriteLine($"History 512², 50 entries, {elapsed.Count} restores median {elapsed[elapsed.Count/2]:F2} "+
            $"p95 {elapsed[elapsed.Count*95/100]:F2} ms, process peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--sampling-save" or "--sampling-open",var samplingFolder])
        {
            SamplingTrial.Run(samplingFolder,args[0]=="--sampling-save");
            return;
        }
        if (args is ["--desktop-package",var outputDirectory])
        {
            DesktopPackageTrial.Run(outputDirectory);
            return;
        }
        if (args is ["--apply-reference"])
        {
            ApplyTrial.ExportReference();
            return;
        }
        if (args is ["--zoom",var zoomFile])
        {
            Queue();
            var photo=PhotoFile.Load(zoomFile);
            var window=new Editor();
            var panel=(System.Windows.FrameworkElement)window.Content;
            panel.Measure(new(1100,720));
            panel.Arrange(new(0,0,1100,720));
            window.SetPhoto(new(photo),PhotoFile.Bitmap(photo,photo.Original),zoomFile);
            var trial=ZoomTrial.Run(window);
            var frame=new DispatcherFrame();
            trial.ContinueWith(_=>window.Dispatcher.BeginInvoke(()=>frame.Continue=false));
            Dispatcher.PushFrame(frame);
            trial.GetAwaiter().GetResult();
            window.Close();
            return;
        }
        if (args is ["--photoshop",_,_,"--apply"])
        {
            Environment.ExitCode=ApplyTrial.Run(args);
            return;
        }
        if (args is ["--capture" or "--capture16",var w,var h,var raw])
        {
            CaptureTrial.Run(int.Parse(w),int.Parse(h),raw,args[0]=="--capture16" ? 16 : 8);
            return;
        }
        if (args is ["--replay",var archive,var sourcePath,var referencePath])
        {
            var original=PhotoFile.Load(sourcePath);
            var restored=SessionFile.Open(archive).Restore(original).State;
            restored.ValidateFinal();
            var actual=FinalRenderer.Render(restored.Map,PhotoExport.Decode(original,default));
            Check(actual.SequenceEqual(PhotoExport.Decode(PhotoFile.Load(referencePath),default)),"RGB8 session output changed");
            Console.WriteLine("Existing RGB8 session matched the reference export.");
            return;
        }
        if (args is ["--rgb16-window",var input,var outputPath])
        {
            Queue();
            WindowTrial(PhotoFile.Load(input),outputPath,Path.GetFileName(input));
            return;
        }
        if (args is ["--reject16",var invalid])
        {
            try { PhotoFile.Load(invalid); }
            catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException)
            { Console.WriteLine(e.Message); return; }
            throw new Exception("Accepted invalid RGB16 input.");
        }
        if (args is ["--color",var colorFolder]) { Queue(); ColorTrial.Run(colorFolder); return; }
        if (args is ["--large",var largePath]) { LargeTrial.Run(largePath); return; }
        if (args is ["--bends"]) { BendTrial(); return; }
        if (args is ["--full",var path]) { ExportTrial.Run(path); return; }
        try { PhotoExport.CheckMemory(8192,5464,1024); throw new Exception("Memory gate bypassed."); }
        catch (IOException) {}
        if (args.Length>0) SessionFiles(Path.GetDirectoryName(args[1])!);
        Controls();
        Queue();
        Influence();
        History();
        CurveManagement();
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

    static void WindowTrial(Photo photo,string output,string name="large.jpg")
    {
        string label=photo.HasAlpha || photo.Depth==16 ? photo.Format : "JPEG";
        var window=new Editor();
        var panel=(System.Windows.FrameworkElement)window.Content;
        panel.Measure(new(1100,720));
        panel.Arrange(new(0,0,1100,720));
        var original=PhotoFile.Bitmap(photo,photo.Original);
        window.SetPhoto(new(photo),original,name);
        Check(window.Canvas.Cursor==Cursors.Arrow && window.Draw.IsEnabled && window.DrawProtection.IsEnabled,
            "new photo starts in Select");
        Check(!window.ZoomSelection.IsEnabled && !window.ViewShortcut(Key.D2,Mod.Control) &&
            window.FitButton.IsEnabled && window.ActualButton.IsEnabled,"photo without curve zoom");
        Press(window.Draw);
        Check(window.ViewShortcut(Key.D1,Mod.Control),"Ctrl+1");
        Point blank=new(200,200);
        var startView=window.Canvas.View;
        Check(window.Canvas.Cursor==Cursors.Cross && !window.PanGesture(MouseButton.Left),
            "zoom preserves drawing");
        var click=startView.Image(blank);
        window.AddAnchor(click);
        Check(!window.ZoomSelection.IsEnabled,"one anchor cannot be framed as a curve");
        window.BeginPan(blank,MouseButton.Right);
        Check(window.Canvas.Cursor==CanvasCursors.OpenHand && CanvasCursors.OpenHand!=Cursors.Hand,"open palm on press");
        var end=blank+new Point(40,20);
        window.FinishPan(end,MouseButton.Right);
        Check(window.Canvas.View!=startView &&
            window.Canvas.First==click && window.Canvas.Draft==null && window.Canvas.Cursor==Cursors.Cross,
            "right drag leaves unfinished trace intact");
        window.ClearSession();
        window.SetPhoto(new(photo),original,name);
        void Drain(bool rejected=false)
        {
            var dispatcher=window.Dispatcher;
            var frame=new DispatcherFrame();
            var task=window.Pending;
            task.ContinueWith(_=>dispatcher.BeginInvoke(()=>frame.Continue=false));
            Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
            Check(window.Canvas.Invalid==rejected,window.Status.Text);
        }
        void Press(Button button)
        {
            Check(button.IsEnabled,"disabled "+button.Content);
            button.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            Drain();
        }
        void AwaitFile(Task task)
        {
            var frame=new DispatcherFrame();
            task.ContinueWith(_=>window.Dispatcher.BeginInvoke(()=>frame.Continue=false));
            Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
        }
        void BindBow()
        {
            Press(window.Draw);
            window.AddAnchor(new(145.5,350.1));
            window.AddAnchor(new(1377.3,364.2));
            Press(window.SelectTool);
            window.Canvas.Draft=window.Canvas.Draft!.Move(new(0,1),new(0,-35)).Move(new(0,2),new(0,-35));
            Press(window.BindDraft);
        }
        void PressKey(Key key)
        {
            Check(window.HandleShortcut(key,0),"Handle "+key);
            Drain();
        }
        void Shortcut(Key key)
        {
            Check(window.HistoryKey(key),"Ctrl+"+key);
            Drain();
        }
        Press(window.Draw);
        using var inputSource=new System.Windows.Interop.HwndSource(
            new System.Windows.Interop.HwndSourceParameters("Curve Warp input test"){WindowStyle=0});
        window.DrawClick(new(150,350),1,Mod.Shift);
        window.UpdatePointer(window.Canvas.View.Screen(new(150,350)));
        window.DrawClick(new(150,350),1);
        Check(window.Canvas.First==new Point(150,350) && window.Canvas.Draft==null &&
            window.Canvas.Cursor==Cursors.Cross,"clicking a lone point keeps drawing");
        window.DrawClick(new(151,350),2);
        var hover=window.Canvas.View.Screen(new(900,400));
        window.UpdatePointer(hover);
        Check(window.Canvas.Guide is { } guide && guide.Start==new Point(150,350) &&
            (guide.End-new Point(900,400)).Length<1e-6 && window.Canvas.Draft==null &&
            !window.CanFinish,"first double-click and provisional segment");
        window.UpdatePointer(window.Canvas.View.Screen(new(-10,400)));
        Check(window.Canvas.Guide==null,"no guide outside photo");
        void CheckSnap(Point pointer,Point expected)
        {
            var screen=window.Canvas.View.Screen(pointer);
            window.UpdatePointer(screen,Mod.Shift);
            Check(window.Canvas.Guide is { } snapped && (snapped.End-expected).Length<1e-6,
                "Shift guide "+expected);
            window.UpdatePointer(screen);
            Check(window.Canvas.Guide is { } free && (free.End-pointer).Length<1e-6,"release Shift");
            window.DrawClick(pointer,1,Mod.Shift);
            Check(window.Canvas.Draft!.Parts[^1].D==expected,"Shift click "+expected);
            Check(window.HandleShortcut(Key.Back,Mod.Shift) && window.Canvas.Draft==null,"remove while snapping");
        }
        foreach (int sign in new[]{-1,1})
        {
            CheckSnap(new(150+100*sign,390),new(150+100*sign,350));
            CheckSnap(new(110,350+100*sign),new(150,350+100*sign));
            CheckSnap(new(150+100*sign,392),new(150+71*sign,421));
            CheckSnap(new(150+100*sign,308),new(150+71*sign,279));
        }
        CheckSnap(new(10,110),new(0,200));
        window.DrawClick(new(1350,350),1);
        var endpointScreen=window.Canvas.View.Screen(new(1350,350));
        window.UpdatePointer(endpointScreen);
        Check(window.Canvas.Cursor==CanvasCursors.Finish && window.Canvas.Guide==null,"finish cursor");
        window.UpdatePointer(null);
        Check(window.Canvas.Cursor==Cursors.Cross,"leave resets finish cursor");
        window.UpdatePointer(hover);
        Check(window.Canvas.Guide?.Start==new Point(1350,350),"guide follows last anchor");
        window.DrawClick(new(900,400),1);
        window.UpdatePointer(hover);
        RoutedKey(Key.Back,true,window.Canvas);
        window.UpdatePointer(hover);
        Check(window.Canvas.Guide?.Start==new Point(1350,350) && window.Canvas.Cursor==Cursors.Cross &&
            window.Canvas.Draft!.Parts.Length==1,"canvas Backspace removes point and resumes guide");
        window.DrawClick(new(850,450),1);
        Check(window.Canvas.Draft!.Parts[^1].A==new Point(1350,350) &&
            window.Canvas.Draft.Parts[^1].D==new Point(850,450),"resume drawing after Backspace");
        RoutedKey(Key.Back,true,window.Canvas);
        RoutedKey(Key.Back,true,window.Canvas);
        Check(window.Canvas.Draft==null &&
            window.Canvas.First==new Point(150,350) && !window.CanFinish,"backspace to first anchor");
        Check(window.HandleShortcut(Key.Back,0,true) && window.Canvas.First!=null,"ignore held backspace");
        Check(window.HandleShortcut(Key.Back,0) && window.Canvas.First==null &&
            !window.Draw.IsEnabled,"backspace leaves draw active");
        window.AddAnchor(new(150,350));
        window.AddAnchor(new(1350,350));
        Shortcut(Key.Z);
        Check(!window.CanFinish && window.Canvas.First!=null,"undo anchor");
        Shortcut(Key.Y);
        window.DrawClick(new(1351,351),2);
        Drain();
        Check(window.Canvas.State!.Features.Single().Path.Parts.Length==1 &&
            window.Canvas.Cursor==Cursors.Arrow && window.Canvas.Preview==original,"automatic identity bind");
        Press(window.Undo);
        Check(window.BindDraft.IsEnabled && window.Canvas.Guide==null &&
            window.Canvas.Draft!.Parts.Length==1 && window.Canvas.Draft.Parts[0].D==new Point(1350,350),
            "double-click finishes without a stray segment");
        var trace=window.Canvas.Draft!;
        var handlePoint=window.Canvas.View.Screen(trace.Parts[0].B);
        window.UpdatePointer(handlePoint);
        Check(window.Canvas.Cursor==CanvasCursors.MoveHandle,"unbound handle cursor");
        window.UpdatePointer(handlePoint,Mod.Control);
        Check(window.Canvas.Cursor==Cursors.SizeAll,"Ctrl moves whole draft");
        Check(window.BeginDrag(handlePoint),"unbound handle");
        Check(window.Canvas.Cursor==CanvasCursors.MoveHandle,"keep handle cursor while dragging");
        for (int i=1;i<=100;i++) window.UpdateDrag(handlePoint+new Point(0,i*.1),0);
        window.EndDrag();
        var refined=window.Canvas.Draft;
        var refinedWork=window.PendingPreparation!;
        AwaitFile(refinedWork);
        Check(refinedWork.Result?.Features[0].Path==refined && window.Canvas.State!.Features.IsEmpty &&
            window.Canvas.Preview==original,"prepare refined trace without binding");
        Shortcut(Key.Z);
        Check(window.Canvas.Draft==trace && window.Canvas.Preview==original,"undo unbound drag");
        Shortcut(Key.Y);
        Check(window.Canvas.Draft==refined,"redo unbound drag");
        window.BindDraft.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        PressKey(Key.Escape);
        Check(window.Canvas.Draft==refined && window.BindDraft.IsEnabled && window.List.Items.Count==0,
            "cancel pending binding");
        Press(window.BindDraft);
        Press(WorkspaceTrial.CurveLock(window,0));
        Press(window.Undo);
        Press(window.Undo);
        Check(window.Canvas.Draft==refined && window.List.Items.Count==0,"undo early protection");
        Press(window.Redo);
        Press(window.Redo);
        Check(window.Canvas.State!.Features[0].Protected,"redo early protection");
        for (int i=0;i<4;i++) Press(window.Undo);
        Check(!window.Undo.IsEnabled && window.Canvas.First==null && window.Canvas.Draft==null,"undo creation");
        Press(window.Draw);
        window.AddAnchor(new(100,200));
        PressKey(Key.Escape);
        Check(window.Redo.IsEnabled,"cancel drawing preserves redo");
        window.SetPhoto(new(photo),original,name);
        Check(!window.Undo.IsEnabled && !window.Redo.IsEnabled,"new photo clears history");
        BindBow();
        Check(window.Canvas.Preview==original,"display identity");
        var timer=Stopwatch.StartNew();
        var pending=window.PendingPreparation!;
        AwaitFile(pending);
        var cold=window.Canvas.State!;
        Check(pending.Result?.Preparations==1 && pending.Result.Features[0].Path==cold.Features[0].Path &&
            cold.Preparations==0 && pending.Result.Map==cold.Map && window.Canvas.Preview==original,
            "stale draft replaced without changing binding");
        Console.WriteLine($"{label} background preparation after bind {timer.Elapsed.TotalMilliseconds:F1} ms");
        timer.Restart();
        Press(window.BestFitButton);
        Check(window.Canvas.Preview!=original,"display edit");
        Console.WriteLine($"{label} first WPF command {timer.Elapsed.TotalMilliseconds:F1} ms");
        var accepted=window.Canvas.State!;
        var target=accepted.Features[0].Path;
        timer.Restart();
        var reference=cold.Edit(0,target);
        PhotoFile.Bitmap(photo,reference.Pixels);
        Console.WriteLine($"{label} cold edit + bitmap {timer.Elapsed.TotalMilliseconds:F1} ms");
        Check(accepted.Preparations==1 && accepted.Pixels.SequenceEqual(reference.Pixels) &&
            window.PendingPreparation==null,"prepared edit matches cold render");
        var latest=target.Transform(p=>p+new Point(0,2));
        window.Request(target.Transform(p=>p+new Point(0,1000)));
        window.Request(latest);
        Drain();
        Check(window.Canvas.State!.Features[0].Path==latest,"latest target wins");
        Press(window.Undo);
        Check(window.Canvas.State==accepted,"undo target");
        Press(window.Redo);
        Check(window.Canvas.State!.Features[0].Path==latest,"redo target");
        Press(window.Undo);
        window.Request(latest);
        Shortcut(Key.Z);
        Check(window.Canvas.State==accepted && window.Redo.IsEnabled,"undo in-flight edit");
        window.Request(latest);
        PressKey(Key.Escape);
        Check(window.Canvas.State==accepted,"cancel pending command");
        window.Request(target.Transform(p=>p+new Point(0,1000)));
        var invalid=window.Pending;
        var wait=new DispatcherFrame();
        invalid.ContinueWith(_=>window.Dispatcher.BeginInvoke(()=>wait.Continue=false));
        Dispatcher.PushFrame(wait);
        invalid.GetAwaiter().GetResult();
        Check(window.Canvas.Invalid && window.Canvas.State==accepted,"invalid draft retains preview");
        PressKey(Key.Escape);
        panel.UpdateLayout();
        var bitmap=new RenderTargetBitmap(1100,720,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(panel);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file=new FileStream(output,FileMode.CreateNew);
        encoder.Save(file);

        // Exercise pointer edits after timing the first Best fit command.
        window.SetPhoto(new(photo),original,name);
        BindBow();
        var bound=window.Canvas.State!;
        var curve=bound.Features[0].Path.Parts[0];
        var middle=window.Canvas.View.Screen(curve.At(.5));
        var shift=new Point(0,4)*window.Canvas.View.Scale;
        Press(window.Overlays);
        window.UpdatePointer(middle);
        Check(window.Canvas.Cursor==Cursors.Arrow,"no drag cursor on hidden stroke");
        Check(window.Canvas.Hidden && !window.ZoomSelection.IsEnabled && window.Overlays.Tag==null &&
              !window.BeginDrag(middle),"hidden curve");
        Press(window.Overlays);
        Check(!window.Canvas.Hidden && Equals(window.Overlays.Tag,"ActiveTool"),"visible curve");
        Check(!window.BeginDrag(middle+new Point(0,15)) && window.BeginDrag(middle),"stroke hit");
        window.UpdateDrag(middle+shift,0);
        window.UpdateDrag(middle+shift*2,0);
        Drain();
        Check(!window.Canvas.State!.Pixels.SequenceEqual(bound.Pixels),"photo during drag");
        PressKey(Key.Escape);
        Check(window.Canvas.State==bound && window.Canvas.Preview==original,"cancel drag");
        Check(window.BeginDrag(middle),"restart drag");
        window.UpdateDrag(middle+shift,0);
        window.UpdateDrag(middle+shift*2,0);
        window.EndDrag();
        Drain();
        var moved=window.Canvas.State!;
        foreach (var (id,pos) in moved.Features[0].Path.Controls())
        {
            var before=bound.Features[0].Path.Controls().Single(c=>c.Id==id).Position;
            Check((pos-before-new Point(0,8)).Length<1e-8,"absolute stroke translation");
        }
        Check(!moved.Pixels.SequenceEqual(bound.Pixels) && moved.Source(0,0,.5)==curve.At(.5),"bound translation");
        void Compare(System.Windows.RoutedEvent evt) =>
            window.OriginalButton.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){RoutedEvent=evt});
        Compare(Button.PreviewMouseLeftButtonDownEvent);
        Check(window.Canvas.Compare && Equals(window.OriginalButton.Tag,"ActiveTool"),"hold original");
        Compare(Button.PreviewMouseLeftButtonUpEvent);
        Check(!window.Canvas.Compare && window.OriginalButton.Tag==null && window.Canvas.State==moved,"release original");
        Press(window.Undo);
        Check(window.Canvas.State==bound && window.Canvas.Preview==original,"undo whole drag");
        var endpointArm=window.Canvas.View.Screen(curve.B);
        Check(window.BeginDrag(endpointArm),"grab endpoint handle");
        window.UpdateDrag(endpointArm+shift*5,0);
        window.EndDrag();
        Drain();
        Check(!window.Canvas.State!.Pixels.SequenceEqual(bound.Pixels) &&
              window.Canvas.State.Features[0].Path.Parts[0].C==curve.C,"single handle deformation");

        // Off-grid joins on a long photograph. An independent tangent edit
        // previously failed the continuous check even at a few original pixels.
        window.SetPhoto(new(photo),original,name);
        Press(window.Draw);
        double scale=photo.Width/6000.0;
        for (int i=0;i<=3;i++)
            window.AddAnchor(new Point(650+1500*i,1710+i*114)*scale);
        Press(window.SelectTool);
        var speculative=window.PendingPreparation!;
        Press(window.BindDraft);
        Check(window.PendingPreparation==speculative,"reuse preparation through bind");
        var joined=window.Canvas.State!;
        var source=joined.Features[0].Path;
        var arm=window.Canvas.View.Screen(source.Parts[1].B);
        Check(window.BeginDrag(arm),"grab independent handle");
        window.UpdateDrag(arm+shift,System.Windows.Input.ModifierKeys.Alt);
        Check(window.Canvas.Draft!.Parts[0]==source.Parts[0],"Alt leaves opposite arm alone");
        PressKey(Key.Escape);
        Check(window.PendingPreparation==speculative,"cancel drag keeps preparation");
        foreach (var handle in new[]{source.Parts[1].B,source.Parts[0].C})
        {
            var down=window.Canvas.View.Screen(handle);
            Check(window.BeginDrag(down),"grab bound handle");
            var delta=new Point(0,60*scale);
            window.UpdateDrag(down+delta*window.Canvas.View.Scale,0);
            window.EndDrag();
            Drain();
            var result=window.Canvas.State!;
            var parts=result.Features[0].Path.Parts;
            var left=parts[0].C-source.Parts[0].C;
            var right=parts[1].B-source.Parts[1].B;
            Check((left+right).Length<1e-8 && ((handle==source.Parts[1].B?right:left)-delta).Length<1e-8,
                "linked handle positions");
            Check(!result.Pixels.SequenceEqual(joined.Pixels) && result.ErrorBound<=.05,"handle deforms photo");
            for (int j=0;j<parts.Length;j++)
            for (int k=0;k<=100;k++)
            {
                double t=k/100.0;
                Check((result.Map.Forward(source.Parts[j].At(t))-parts[j].At(t)).Length<=.05,"handle correspondence");
            }
            Press(window.Undo);
            Check(window.Canvas.State==joined,"undo handle");
        }

        var bend=source.MoveLinked(new(1,1),new(0,480*scale));
        window.Request(bend);
        Drain();
        var approximate=window.Canvas.State!;
        Check(approximate.Approximate && approximate.ErrorBound<=approximate.PreviewLimit &&
              approximate.Features[0].Path==bend && !approximate.Pixels.SequenceEqual(joined.Pixels) &&
              window.Accuracy.Text.Contains("Approximate"),"approximate preview");
        Check(window.ApplyPreview.IsEnabled && window.FullExport.IsEnabled,"accepted bend export enabled");
        var bendPreview=Path.ChangeExtension(output,"bend-preview.png");
        window.SavePreview(bendPreview);
        Check(PhotoFile.Load(bendPreview).Original.SequenceEqual(approximate.Pixels),"exact bent preview");
        var bendFull=Path.ChangeExtension(output,PhotoExport.Format(name)=="TIFF" ? "bend-full.tiff" : "bend-full.png");
        AwaitFile(window.SaveFull(bendFull));
        Check(window.Canvas.State==approximate && window.Accuracy.Text.Contains("Approximate") &&
            File.Exists(bendFull),window.Status.Text);
        if (photo.Depth==16 || photo.HasAlpha)
        {
            Check(window.Metadata.Text.Contains(photo.Format),"source channels");
            void VerifyDetail<T>() where T : unmanaged, IEquatable<T>
            {
                var samples=PhotoExport.Decode<T>(photo,default,out _);
                var saved=PhotoExport.Decode<T>(PhotoFile.Load(bendFull),default,out _);
                Check(FinalRenderer.Render(approximate.Map,samples,alpha:photo.HasAlpha).SequenceEqual(saved),"approximate export");
                window.MethodPicker.SelectedIndex=(int)Interpolation.Lanczos3;
                Press(window.ActualButton);
                AwaitFile(window.InspectionPending);
                var detail=window.Canvas.Detail ?? throw new Exception("Missing detail "+window.DetailStatus.ToolTip);
                void CheckDisplay(BitmapSource bitmap,T[] expected)
                {
                    var r=detail.Bounds;
                    int n=photo.Channels;
                    var pixels=new byte[r.Width*r.Height*n];
                    bitmap.CopyPixels(pixels,r.Width*n,0);
                    for (int row=0;row<r.Height;row++)
                    for (int i=0;i<r.Width*n;i++)
                    {
                        int index=((row+r.Y)*photo.Width+r.X)*n+i;
                        if (photo.HasAlpha && photo.Depth==16 && i%4 is 0 or 2) index^=2;
                        int channel=expected is ushort[] words ? (words[index]+128)/257 : ((byte[])(Array)expected)[index];
                        if (pixels[row*r.Width*n+i]!=channel) throw new Exception("Incorrect display sample.");
                    }
                }
                CheckDisplay(detail.Original,samples);
                CheckDisplay(detail.Baseline!,saved);
                CheckDisplay(detail.Corrected,FinalRenderer.Render(approximate.Map,samples,method:Interpolation.Lanczos3,alpha:photo.HasAlpha));
            }
            if (photo.Depth==16) VerifyDetail<ushort>(); else VerifyDetail<byte>();
            window.Close();
            Console.WriteLine($"{photo.Format} approximate export and inspection passed.");
            return;
        }
        var bentPixels=PhotoExport.Decode(PhotoFile.Load(bendFull),default);
        var originalPixels=PhotoExport.Decode(photo,default);
        void Inspect(bool compare)
        {
            AwaitFile(window.InspectionPending);
            var detail=window.Canvas.Detail ?? throw new Exception("Missing detail "+window.DetailStatus.ToolTip);
            var rect=detail.Bounds;
            var bitmap=compare ? detail.Original : detail.Corrected;
            byte[] data=new byte[rect.Width*rect.Height*3];
            bitmap.CopyPixels(data,rect.Width*3,0);
            Check(window.Canvas.Compare==compare && window.DetailStatus.Text=="Full resolution","inspection state");
            for (int y=0;y<rect.Height;y++)
                Check(data.AsSpan(y*rect.Width*3,rect.Width*3).SequenceEqual((compare ? originalPixels : bentPixels)
                    .AsSpan(((rect.Y+y)*photo.Width+rect.X)*3,rect.Width*3)),"inspection matches full image");
        }
        var inspectionTimer=Stopwatch.StartNew();
        Press(window.ActualButton);
        Inspect(false);
        var firstDetail=window.Canvas.Detail!;
        Console.WriteLine($"Actual {firstDetail.Bounds}, cold {inspectionTimer.ElapsedMilliseconds} ms");
        var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(window.Canvas).DpiScaleX;
        Check(Math.Abs(window.Canvas.View.Scale*dpi-1)<1e-9,"actual device scale");
        void CheckScreen(byte[] expected)
        {
            // A long saved path wraps in the status bar. Layout can request a
            // different inspection crop even when the zoom stays at 100%.
            panel.UpdateLayout();
            AwaitFile(window.InspectionPending);
            // The completed crop invalidates Surface. Paint it before reading
            // the offscreen visual, which has no presentation loop of its own.
            panel.UpdateLayout();
            var area=(window.Canvas.Detail ?? throw new Exception("Missing inspection after layout")).Bounds;
            Check(area.Width==(int)Math.Round(window.Canvas.ActualWidth*dpi) &&
                area.Height==(int)Math.Round(window.Canvas.ActualHeight*dpi),"inspection covers resized canvas");
            var screen=new RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth*dpi),
                (int)Math.Ceiling(panel.ActualHeight*dpi),96*dpi,96*dpi,System.Windows.Media.PixelFormats.Pbgra32);
            screen.Render(panel);
            var corner=window.Canvas.TranslatePoint(default,panel);
            var row=new byte[area.Width*4];
            for (int y=1;y<area.Height-1;y++)
            {
                screen.CopyPixels(new((int)Math.Round(corner.X*dpi),(int)Math.Round(corner.Y*dpi)+y,area.Width,1),
                    row,row.Length,0);
                for (int x=1;x<area.Width-1;x++)
                {
                    int i=3*((area.Y+y)*photo.Width+area.X+x);
                    if (row[4*x]!=expected[i+2] || row[4*x+1]!=expected[i+1] || row[4*x+2]!=expected[i])
                        throw new Exception($"Actual screen mismatch at {x},{y}, DPI scale {dpi}, origin {corner}, area {area}, view {window.Canvas.View.Origin}, status {window.Status.Text}");
                }
            }
        }
        Press(window.Overlays);
        CheckScreen(bentPixels);
        Check(window.AntiAlias.IsChecked==true,"adaptive filtering defaults on");
        window.AntiAlias.IsChecked=false;
        AwaitFile(window.InspectionPending);
        var plain=FinalRenderer.Render(approximate.Map,originalPixels,antiAlias:false);
        CheckScreen(plain);
        var plainPath=Path.ChangeExtension(output,"plain.png");
        var inspected=window.InspectionPixels;
        AwaitFile(window.SaveFull(plainPath));
        Check(inspected!=null && ReferenceEquals(inspected,window.InspectionPixels),"Reuse decode after export");
        Check(PhotoExport.Decode(PhotoFile.Load(plainPath),default).SequenceEqual(plain),"unfiltered export");
        int changedChannels=plain.Where((value,i)=>value!=bentPixels[i]).Count();
        Check(changedChannels>0 && changedChannels<plain.Length,"selective filtering on bent photograph");
        Console.WriteLine($"Adaptive bend changed {changedChannels} channels");
        window.AntiAlias.IsChecked=true;
        Inspect(false);
        Check(window.Canvas.State==approximate,"anti-alias preserves accepted correction");
        void HoldBaseline(System.Windows.RoutedEvent evt) =>
            window.Baseline.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice,0,MouseButton.Left){RoutedEvent=evt});
        foreach (var method in new[]{Interpolation.Mitchell,Interpolation.Lanczos3,Interpolation.Bilinear})
        {
            window.MethodPicker.SelectedIndex=(int)method;
            AwaitFile(window.InspectionPending);
            var filtered=FinalRenderer.Render(approximate.Map,originalPixels,method:method);
            Check(!filtered.SequenceEqual(bentPixels) && window.Canvas.State==approximate &&
                window.Baseline.IsEnabled,"comparison preserves accepted frame");
            CheckScreen(filtered);
            Check(window.HandleShortcut(Key.I,Mod.Control) && window.Canvas.ShowBaseline,"Hold Ctrl+I");
            CheckScreen(bentPixels);
            window.DeactivateEditor(window,EventArgs.Empty);
            Check(!window.Canvas.ShowBaseline && window.DetailStatus.ToolTip.ToString()!.Contains("Final sampling"),
                "Bicubic release and inspection sampling");
            HoldBaseline(Button.PreviewMouseLeftButtonDownEvent);
            CheckScreen(bentPixels);
            HoldBaseline(Button.PreviewMouseLeftButtonUpEvent);
            CheckScreen(filtered);
            var selectedPath=Path.ChangeExtension(output,method+".png");
            AwaitFile(window.SaveFull(selectedPath));
            Check(PhotoExport.Decode(PhotoFile.Load(selectedPath),default).SequenceEqual(filtered),"chosen export kernel");
        }
        window.MethodPicker.SelectedIndex=(int)Interpolation.Lanczos3;
        window.MethodPicker.SelectedIndex=(int)Interpolation.CatmullRom;
        Inspect(false);
        Check(!window.Baseline.IsEnabled,"default restored");
        Press(window.Overlays);
        // Measure frame reuse across Compare only, after the overlays status
        // message has replaced any wrapped export path.
        panel.UpdateLayout();
        Inspect(false);
        firstDetail=window.Canvas.Detail!;
        Compare(Button.PreviewMouseLeftButtonDownEvent);
        Inspect(true);
        CheckScreen(originalPixels);
        Compare(Button.PreviewMouseLeftButtonUpEvent);
        Check(window.Canvas.Detail==firstDetail,"instant full comparison");
        void RoutedKey(Key key,bool down,System.Windows.UIElement? target=null)
        {
            var e=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                inputSource,Environment.TickCount,key)
            {
                RoutedEvent=down ? System.Windows.Input.Keyboard.PreviewKeyDownEvent :
                    System.Windows.Input.Keyboard.PreviewKeyUpEvent
            };
            (target ?? window.Radius).RaiseEvent(e);
            Check(e.Handled,"routed shortcut "+key);
        }
        RoutedKey(Key.O,true);
        Check(window.Canvas.Compare,"O holds original");
        RoutedKey(Key.O,false);
        Check(!window.Canvas.Compare,"O release");
        Check(window.ViewShortcut(Key.B,Mod.Control) && window.Canvas.Compare,"Ctrl+B holds original");
        Check(window.ReleaseComparison(Key.LeftCtrl) && !window.Canvas.Compare,"Ctrl release");
        Check(!window.ViewShortcut(Key.O,Mod.Control),"Ctrl+O reserved for opening a photo");
        var onLine=window.Canvas.View.Screen(bend.Parts[1].At(.5));
        Check(window.Canvas.Cursor==Cursors.Arrow && !window.PanGesture(MouseButton.Left) &&
            window.PanGesture(MouseButton.Right),"explicit pan gestures only");
        Check(!window.HandleShortcut(Key.Space,0) && !window.HandleShortcut(Key.Back,0) &&
            !window.PanGesture(MouseButton.Left),"no keyboard pan");
        var background=window.Canvas.View.Screen(new(770,820));
        Check(window.AnchorMenu(background)==null,"background allows right pan");
        window.BeginPan(background,MouseButton.Left);
        Check(window.Canvas.Cursor==Cursors.Arrow,"left drag cannot pan");
        window.BeginPan(background,MouseButton.Right);
        window.FinishPan(background,MouseButton.Left);
        Check(window.Canvas.Cursor==CanvasCursors.OpenHand,"captured right pan keeps palm");
        var shiftPan=new Point(20,10)*(1/dpi);
        window.FinishPan(background+shiftPan,MouseButton.Right);
        Check(window.Canvas.Cursor==Cursors.Arrow && window.Canvas.State==approximate,"right pan ends");
        window.BeginPan(background,MouseButton.Right);
        window.FinishPan(background-shiftPan,MouseButton.Right);
        var menuView=window.Canvas.View;
        Check(window.AnchorMenu(onLine)?.Items.OfType<MenuItem>().Any(i=>Equals(i.Header,"Insert anchor"))==true,
            "right press on stroke opens insert menu");
        var jointPoint=window.Canvas.View.Screen(bend.Parts[1].A);
        window.UpdatePointer(jointPoint);
        Check(window.Canvas.Cursor==CanvasCursors.MoveAnchor,"interior anchor move cursor");
        window.UpdatePointer(background);
        Check(window.Canvas.Cursor==Cursors.Arrow,"background restores arrow");
        Check(window.AnchorMenu(jointPoint)?.Items.OfType<MenuItem>().Any(i=>Equals(i.Header,"Remove anchor") && i.IsEnabled)==true,
            "bound interior anchor offers removal");
        window.MovePan(jointPoint+shiftPan);
        Check(window.Canvas.View==menuView && window.Canvas.Cursor==Cursors.Arrow,"menu does not pan");
        Press(window.Overlays);
        Check(window.AnchorMenu(onLine)==null,"hidden line allows pan");
        Press(window.Overlays);
        inspectionTimer.Restart();
        window.PanBy(new Point(37,-55)*(1/dpi));
        window.PanBy(new Point(-81,22)*(1/dpi));
        Check(window.Canvas.Detail==null,"obsolete crop hidden");
        Inspect(false);
        Check(window.Canvas.Detail!.Bounds.X==firstDetail.Bounds.X+44,"latest pan wins");
        Console.WriteLine($"Pan {inspectionTimer.ElapsedMilliseconds} ms");
        window.ZoomTo(new(100,130),2);
        Inspect(false);
        window.PanBy(new(11,4));
        RoutedKey(Key.F,true);
        Check(window.Canvas.Detail==null,"F fits");
        var fitted=window.Canvas.View;
        Check(window.Canvas.Cursor==Cursors.Arrow,"fit has no automatic hand");
        Press(window.ActualButton);
        Check(window.ViewShortcut(Key.F,Mod.Control) && window.Canvas.View==fitted,"Ctrl+F fits");
        AwaitFile(window.InspectionPending);
        Check(window.Canvas.Detail==null && window.Canvas.State==approximate,"fit cancels refinement");
        Check(Editor.OutputPath("sample",3)=="sample.tif" && PhotoExport.Format("a.TiFf")=="TIFF" &&
            PhotoExport.DestinationError("preview.tif",false,16)!=null &&
            PhotoExport.DestinationError("rgb8.tiff",true,8)!=null,"TIFF extension guards");
        Check(Editor.OutputPath("sample",1)=="sample.png" && Editor.OutputPath("sample",2)=="sample.jpg" &&
            Editor.OutputPath("sample.JPEG",1)=="sample.JPEG","export extensions");
        var jpeg=Path.ChangeExtension(output,"bend-full.JPEG");
        AwaitFile(window.SaveFull(jpeg));
        Check(File.Exists(jpeg) && window.Status.Text.Contains("JPEG") &&
            window.Canvas.State==approximate,window.Status.Text);
        Check(PhotoExport.DestinationError(jpeg,true)!=null &&
            PhotoExport.DestinationError("preview.jpg",false)!=null,"JPEG overwrite and preview guards");
        Check(bentPixels.SequenceEqual(CurveWarp.Imaging.FinalRenderer.Render(approximate.Map,
            PhotoExport.Decode(photo,default))),"full export keeps accepted bend");
        var approxPath=Path.ChangeExtension(output,"bend.curvewarp");
        AwaitFile(window.SaveSessionFile(approxPath));
        var reopened=SessionFile.Open(approxPath).Restore(photo);
        reopened.State.ValidateFinal();
        Check(reopened.State.Approximate && reopened.State.Pixels.SequenceEqual(approximate.Pixels),
            "approximate session");
        for (int j=0;j<bend.Parts.Length;j++)
        for (int k=0;k<=1000;k++)
        {
            double t=k/1000.0;
            var error=approximate.Map.Forward(source.Parts[j].At(t))-bend.Parts[j].At(t);
            Check(error.Length<=approximate.ErrorBound,"continuous preview bound");
        }
        var extra=approximate.Bind(new([Cubic.Line(new(200,800),new(1100,830))]));
        extra.ValidateFinal();
        Check(extra.Approximate && extra.Map==approximate.Map && extra.Pixels.SequenceEqual(approximate.Pixels),
            "bind preserves approximate frame");
        Reject(()=>extra.Edit(0,bend,allowApproximation:false),"strict bind restoration");
        Check(extra.Edit(0,bend).Approximate,"automatic preview after binding");
        foreach (var (index,aa) in new[]{(3,true),(1,true),(3,true),(2,true),(0,true),(0,false),(0,true)})
        {
            Press(window.Undo);
            Check(window.Canvas.State==approximate && window.MethodPicker.SelectedIndex==index &&
                window.AntiAlias.IsChecked==aa,"ordered sampling history across inspection and exports");
        }
        Press(window.Undo);
        Check(window.Canvas.State==joined && window.Accuracy.Text=="","undo approximate preview");
        Press(window.Redo);
        Check(window.Accuracy.Text.Contains("Approximate") &&
            window.Canvas.State!.Pixels.SequenceEqual(approximate.Pixels),"redo approximate preview");

        Press(window.ActualButton);
        Inspect(false);
        var beforeDrag=window.Canvas.Detail;
        var bendHandle=window.Canvas.View.Screen(bend.Parts[1].B);
        Check(window.BeginDrag(bendHandle) && window.Canvas.Detail==null,"drag returns to fast preview");
        window.UpdateDrag(bendHandle+new Point(0,-1),0);
        window.EndDrag();
        Drain();
        AwaitFile(window.InspectionPending);
        Check(window.Canvas.State!=approximate && window.Canvas.Detail!=null &&
            window.Canvas.Detail!=beforeDrag,"released edit refines at actual size");
        Press(window.Undo);
        Inspect(false);

        window.SetPhoto(new(photo),original,name);
        Press(window.Draw);
        window.AddAnchor(new(6,390));
        window.AddAnchor(new(1528,420));
        PressKey(Key.Enter);
        var edge=window.Canvas.State!.Features[0].Path;
        Trace Translate(double y)=>edge.Transform(p=>p+new Point(0,y));
        var midpoint=window.Canvas.View.Screen(edge.Parts[0].At(.5));
        Check(window.BeginDrag(midpoint),"start partial drag");
        window.UpdateDrag(midpoint+new Point(0,3)*window.Canvas.View.Scale,0);
        Drain();
        var partial=window.Canvas.State!;
        window.UpdateDrag(midpoint+new Point(0,10)*window.Canvas.View.Scale,0);
        window.EndDrag();
        Drain(true);
        Check(window.Canvas.State==partial,"failed release keeps last valid");
        Press(window.Undo);
        Check(window.Canvas.Preview==original,"undo partial drag");
        Press(window.Redo);
        Check(!window.Canvas.Invalid && window.Canvas.State==partial,"redo valid part only");
        Press(window.Undo);
        window.Request(Translate(0));
        Drain();
        Check(window.Redo.IsEnabled,"unchanged edit keeps redo");
        window.Request(Translate(10));
        Drain(rejected:true);
        Check(window.Status.Text.Contains("folds") && window.Canvas.Preview==original,"fixed edge fold");
        PressKey(Key.Escape);
        window.Request(Translate(3));
        Drain();
        var shifted=window.Canvas.State!;
        Check(shifted.Map.Width==photo.Width && shifted.Map.Height==photo.Height &&
              !shifted.Pixels.SequenceEqual(photo.Original),"fixed domain during automatic preview");
        for (int i=0;i<=100;i++)
        {
            double x=photo.Width*i/100.0, y=photo.Height*i/100.0;
            foreach (var p in new Point[]{new(x,0),new(x,photo.Height),new(0,y),new(photo.Width,y)})
                Check(shifted.Map.Forward(p)==p && shifted.Map.Inverse(p)==p,"fixed photo perimeter");
        }
        var image=window.Canvas.Preview;
        Press(window.DrawProtection);
        window.AddAnchor(new(500,800));
        window.AddAnchor(new(900,800));
        Check(window.HandleShortcut(Key.Enter,0),"finish protection with Enter");
        Drain();
        Check(window.Canvas.Preview==image && window.Canvas.State!.Features[1].Protected &&
              !window.Directions.IsEnabled,"protect after fixed-edge edit");
        Press(window.Undo);
        Check(window.Canvas.State==shifted && window.BindDraft.IsEnabled,"undo preview protection");
        Press(window.Redo);
        window.List.SelectedIndex=0;
        window.Request(Translate(2));
        Drain();
        var revised=window.Canvas.State!;
        Check((revised.Map.Forward(shifted.Map.Inverse(new(700,800)))-new Point(700,800)).Length<1e-7,"fixed-edge protection");
        Press(window.Undo);
        Check(window.Canvas.Preview==image && window.Canvas.State!.Features[1].Protected,"edge undo");
        Press(window.Redo);
        Check(window.Canvas.State!.Pixels.SequenceEqual(revised.Pixels),"redo protected edit");
        Press(window.Undo);
        Press(window.Undo);
        Press(window.Undo);
        Check(window.Canvas.Selected==0 && window.Canvas.State!.Pixels.SequenceEqual(shifted.Pixels),
            "selection before drawing");
        Press(window.Undo);
        Check(window.Canvas.State!.Map.Identity,"undo translation");
        Press(window.Undo);
        Press(window.Undo);
        Check(!window.Undo.IsEnabled && window.List.Items.Count==0 && window.Canvas.Preview==original,"undo all");
        Press(window.Redo);
        Press(window.Redo);
        Check(window.HistoryKey(Key.Y) && window.HistoryKey(Key.Y) && window.HistoryKey(Key.Z),
            "rapid redo redo undo");
        Drain();
        Check(window.Canvas.Draft==null && window.Canvas.State!.Pixels.SequenceEqual(shifted.Pixels),
            "only latest restore published");
        for (int i=0;i<3;i++) Press(window.Redo);
        Check(window.Canvas.State!.Pixels.SequenceEqual(revised.Pixels) && !window.Redo.IsEnabled &&
            window.Canvas.State.Source(1,0,.5)==revised.Source(1,0,.5),"full protected redo");

        // Rebuild a non-identity preview through the queue, including a
        // preview-bound second curve and both fixed-angle commands.
        window.SetPhoto(new(photo),original,"two lines");
        Press(window.Draw);
        window.AddAnchor(new(130,180));
        window.AddAnchor(new(610,185));
        PressKey(Key.Enter);
        Press(window.HorizontalButton);
        var horizontal=window.Canvas.State!;
        Press(window.Draw);
        window.AddAnchor(new(1030,530));
        window.AddAnchor(new(1034,860));
        PressKey(Key.Enter);
        Press(window.VerticalButton);
        var both=window.Canvas.State!;
        Check(!horizontal.Map.Identity && !both.Pixels.SequenceEqual(horizontal.Pixels),"both targets edited");
        for (int i=0;i<6;i++) Press(window.Undo);
        Check(window.Canvas.State!.Features.IsEmpty && window.Canvas.Preview==original,"undo both curves");
        Press(window.Redo);
        Press(window.Redo);
        Check(window.HistoryKey(Key.Y),"start uncached restore");
        PressKey(Key.Escape);
        Check(window.Canvas.State!.Map.Identity && window.Redo.IsEnabled,"cancel restore preserves cursor");
        for (int i=0;i<4;i++) Press(window.Redo);
        var restored=window.Canvas.State!;
        Check(restored.Pixels.SequenceEqual(both.Pixels) && window.Canvas.Selected==1 &&
            restored.Source(1,0,.3)==both.Source(1,0,.3),"redo both curves with original correspondence");
        window.List.SelectedIndex=0;
        window.Request(horizontal.Features[0].Path.Transform(p=>p+new Point(0,1)));
        Drain();
        Check(window.Canvas.State!.Features[1]==both.Features[1],"edit older target after restore");
        Press(window.Undo);
        Check(window.Canvas.Selected==0 && window.Canvas.State!.Pixels.SequenceEqual(both.Pixels),
            "restore older selection");
        Press(window.Sources);
        Press(WorkspaceTrial.Eye(window,1));
        Check(window.Canvas.Selected==0 && window.List.SelectedIndex==0 &&
            !window.Canvas.State!.Features[1].Visible && window.Directions.IsEnabled,"hide another curve");
        Press(window.Undo);
        Check(window.Canvas.Selected==0 && window.Canvas.State!.Features[1].Visible,"undo another row's eye");
        Press(WorkspaceTrial.Eye(window,0));
        Check(window.Canvas.ShowSources && Equals(window.Sources.Tag,"ActiveTool") && !window.Directions.IsEnabled &&
            !window.Canvas.State!.Features[0].Visible && window.Canvas.State.Map==both.Map,"hidden controls");
        Press(window.Undo);
        window.InsertAnchor(0,.45);
        Drain();
        Check(window.Canvas.State!.Features[0].Path.Parts.Length==2 && window.Canvas.State.Map==both.Map,
            "bound insertion");
        var insertedPath=window.Canvas.State!.Features[0].Path;
        window.ConfirmDeletion=_=>throw new Exception("Anchor Delete requested curve deletion");
        foreach (var tip in new[]{insertedPath.Parts[0].A,insertedPath.Parts[^1].D})
        {
            window.UpdatePointer(window.Canvas.View.Screen(tip));
            RoutedKey(Key.Delete,true,window.Canvas);
            Check(window.Canvas.State.Features[0].Path==insertedPath,"Delete ignores bound endpoints");
        }
        window.UpdatePointer(window.Canvas.View.Screen(insertedPath.Parts[1].A));
        RoutedKey(Key.Delete,true,window.Canvas);
        Drain();
        Check(window.Canvas.State.Features.Length==2 && window.Canvas.State.Features[0].Path.Parts.Length==1,
            "Delete removes hovered bound anchor");
        Press(window.Undo);
        Check(window.Canvas.State.Features[0].Path==insertedPath,"Undo restores hovered anchor");
        window.ConfirmDeletion=null;
        window.ChangeTrace(p=>p.ConvertJoin(1,Tangent.Corner));
        Drain();
        Check(window.Canvas.State.Features[0].Path.Mode(1)==Tangent.Corner,"change type");
        Press(window.Undo);
        Press(window.Undo);
        Press(WorkspaceTrial.CurveLock(window,0));
        Check(window.Canvas.State!.Features[0].Protected && !window.Directions.IsEnabled,"convert guard");
        Press(window.Undo);
        var resetMenu=window.AnchorMenu(window.Canvas.View.Screen(both.Features[0].Path.Parts[0].A))!;
        resetMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"Reset to source"))
            .RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));
        Drain();
        Check(window.Canvas.State!.Features.Length==2 && window.Canvas.State.Map!=both.Map,"reset selection");
        Press(window.Undo);
        string? question=null;
        window.ConfirmDeletion=prompt=>{ question=prompt; return false; };
        var prior=window.Canvas.State;
        Press(WorkspaceTrial.Bin(window,1));
        Check(question?.Contains("curve 2")==true && window.Canvas.State==prior && window.Canvas.Selected==0,
            "cancel another row's deletion");
        question=null;
        window.UpdatePointer(null);
        Check(window.HandleShortcut(Key.Delete,0) && question?.Contains("curve 1")==true &&
            window.Canvas.State==prior,"Delete shortcut asks before removing selection");
        window.ConfirmDeletion=_=>true;
        Press(WorkspaceTrial.Bin(window,0));
        window.ConfirmDeletion=null;
        Check(window.List.Items.Count==1 && window.Canvas.State!.Features[0]==both.Features[1],"delete earlier");
        Press(window.Undo);
        Press(WorkspaceTrial.CurveLock(window,0));
        Press(WorkspaceTrial.CurveLock(window,0));
        Check(window.Canvas.State!.Features[0].Unbound && window.List.Items.Count==2 &&
            !window.InfluenceControls.IsEnabled && !window.Directions.IsEnabled &&
            ((ListBoxItem)window.List.Items[0]).Content.ToString()!.EndsWith("Unbound"),"unbound row");
        Press(window.Undo);
        Check(window.Canvas.State!.Features[0].Protected,"undo unbind");
        Press(window.Redo);
        Check(!window.HandleShortcut(Key.Escape,0) && window.List.Items.Count==2 &&
            window.Canvas.Draft==null,"retain unbound curve");
        var loose=window.Canvas.State!;
        window.InsertAnchor(0,.5);
        Drain();
        Check(window.Canvas.State!.Map==loose.Map && window.Canvas.State.Features[0].Path.Parts.Length==2,
            "Refine unbound row without warping");
        Press(window.Undo);
        Press(window.Undo);
        Press(window.Undo);
        Check(window.Canvas.State!.Map==both.Map,"restore original binding");

        window.SetPhoto(new(photo),original,"controls");
        BindBow();
        var start=window.Canvas.State!;
        Press(window.TwoPoints);
        window.PlaceReference(0,new(550,320));
        window.PlaceReference(1,new(950,325));
        var refs=window.Canvas.References!.ToArray();
        Check(!window.ApplyPreview.IsEnabled && !window.List.IsEnabled &&
            window.Canvas.State==start && window.ConfirmReferencesIcon.Visibility==System.Windows.Visibility.Visible &&
            window.ReferenceIcon.Visibility==System.Windows.Visibility.Collapsed && window.TwoPoints.IsEnabled &&
            !window.Directions.IsEnabled && window.TwoPoints.ToolTip.ToString()!.Contains("Enter"),"references provisional");
        PressKey(Key.Escape);
        Check(window.Canvas.References==null && window.Canvas.State==start &&
            window.ReferenceIcon.Visibility==System.Windows.Visibility.Visible &&
            window.TwoPoints.ToolTip.ToString()!.StartsWith("Two references"),"cancel references");
        Press(window.TwoPoints);
        window.PlaceReference(0,new(550,320));
        window.PlaceReference(1,new(950,325));
        Press(window.TwoPoints);
        var aligned=window.Canvas.State!;
        var expected=start.Features[0].Path.Through(refs[0],refs[1]);
        Check(EditHistory.Same(aligned.Features[0].Path,expected) &&
            !aligned.Pixels.SequenceEqual(photo.Original),"reference command");
        Press(window.Undo);
        Check(window.Canvas.State==start,"undo reference fit");
        Press(window.Redo);
        foreach (string text in new[]{"99","invalid"})
        {
            window.Radius.Text=text;
            Check(!window.SaveSession.IsEnabled && !window.FullExport.IsEnabled && !window.ApplyPreview.IsEnabled &&
                window.Status.Text.Contains("Esc"),"pending radius blocks all Desktop outputs");
            var blocked=Path.ChangeExtension(output,"pending.png");
            var project=Path.ChangeExtension(output,"pending.curvewarp");
            void Blocked(Action command)
            {
                try { command(); }
                catch (InvalidOperationException) { return; }
                throw new Exception("Pending radius accepted.");
            }
            Blocked(()=>window.SavePreview(blocked));
            Blocked(()=>AwaitFile(window.SaveFull(blocked)));
            Blocked(()=>AwaitFile(window.SaveSessionFile(project)));
            Check(!File.Exists(blocked) && !File.Exists(project),"no pending output");
            window.Radius.Text="Full";
            Check(window.SaveSession.IsEnabled && window.FullExport.IsEnabled && window.ApplyPreview.IsEnabled,
                "restoring radius re-enables outputs");
        }
        window.Radius.Text="invalid";
        Press(window.SetRadius);
        Check(window.Canvas.State==aligned,"invalid radius preserved");
        window.Radius.Text="Full";
        Check(window.Status.Text=="" && window.FullExport.IsEnabled,"revert clears radius error");
        window.Radius.Text="1";
        Press(window.SetRadius);
        Check(window.Canvas.State==aligned && window.Radius.Text=="Full","infeasible radius preserved");
        window.Radius.Text="240";
        Press(window.SetRadius);
        var local=window.Canvas.State!;
        Check(local.Features[0].Radius==240 && window.FullRadius.IsEnabled &&
            !local.Pixels.SequenceEqual(aligned.Pixels),window.Status.Text);
        Press(window.GridButton);
        Check(window.Canvas.ShowGrid && Equals(window.GridButton.Tag,"ActiveTool") && window.Canvas.State==local,"grid is display only");
        panel.UpdateLayout();
        var grid=new RenderTargetBitmap(1100,720,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        grid.Render(panel);
        var gridEncoder=new PngBitmapEncoder();
        gridEncoder.Frames.Add(BitmapFrame.Create(grid));
        using (var stream=new FileStream(Path.ChangeExtension(output,"grid.png"),FileMode.CreateNew))
            gridEncoder.Save(stream);
        Press(window.Undo);
        Check(window.Canvas.ShowGrid && window.Canvas.State==aligned && window.Radius.Text=="Full","undo radius");
        Press(window.Redo);
        Check(window.Radius.Text=="240" && ((System.Windows.Controls.ListBoxItem)window.List.Items[0])
            .ToolTip.ToString()!.Contains("240 px"),"redo radius in panel and tooltip");
        Press(window.FullRadius);
        Check(window.Canvas.State!.Pixels.SequenceEqual(aligned.Pixels),"clear radius");
        Press(window.Undo);
        var export=Path.ChangeExtension(output,"export.png");
        window.SavePreview(export);
        var saved=PhotoFile.Load(export);
        Check(saved.Width==photo.RasterWidth && saved.Height==photo.RasterHeight &&
            saved.Original.SequenceEqual(local.Pixels),"overlay-free preview PNG");
        try { window.SavePreview(export); throw new Exception("overwrote preview"); }
        catch (IOException) {}
        var full=Path.ChangeExtension(output,"full.png");
        AwaitFile(window.SaveFull(full));
        Check(File.Exists(full) && window.Canvas.State==local,window.Status.Text);
        Check(window.Status.Text.Contains(full),"export reports saved location");
        string? exportError=null;
        AwaitFile(window.SaveFull(full,reason=>exportError=reason));
        Check(exportError?.Contains("requires confirmation")==true && window.FullExport.IsEnabled,
            "existing file gives actionable export error");
        var missing=Path.Combine(Path.GetDirectoryName(full)!,"missing","test.png");
        exportError=null;
        AwaitFile(window.SaveFull(missing,reason=>exportError=reason));
        Check(!string.IsNullOrWhiteSpace(exportError) && !File.Exists(missing) && window.Canvas.State==local &&
            window.FullExport.IsEnabled,"failed write reported with session intact");
        var fullPixels=PhotoExport.Decode(PhotoFile.Load(full),default);
        Check(fullPixels.Length==photo.Width*photo.Height*3,"full dimensions");
        Check(fullPixels.SequenceEqual(CurveWarp.Imaging.FinalRenderer.Render(local.Map,
            PhotoExport.Decode(photo,default))),"no grid or controls in final PNG");
        var cancelled=Path.ChangeExtension(output,"cancelled.png");
        var saving=window.SaveFull(cancelled);
        window.CancelOperation.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        AwaitFile(saving);
        Check(!File.Exists(cancelled) && window.Canvas.State==local && window.Undo.IsEnabled,"cancel export");
        Check(window.ResetAll.IsEnabled,"Reset all menu available");
        window.ResetAll.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));
        Drain();
        Check(window.Canvas.State!.Features.IsEmpty && window.Canvas.Preview==original &&
            !window.InfluenceControls.IsEnabled && window.Radius.Text=="","reset clears the selected radius");
        Press(window.Undo);
        Check(window.Canvas.State==local && window.Radius.Text=="240","undo reset all");
        var sessionPath=Path.ChangeExtension(output,"curvewarp");
        AwaitFile(window.SaveSessionFile(sessionPath));
        Check(File.Exists(sessionPath),window.Status.Text);
        var inFlight=window.OpenSessionFile(sessionPath,_=>null);
        Check(window.CancelOperation.Visibility==System.Windows.Visibility.Visible && !window.SaveSession.IsEnabled,"busy while loading");
        window.CancelOperation.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
        AwaitFile(inFlight);
        Check(window.Canvas.State==local && window.Undo.IsEnabled,"cancel open preserves live state");
        AwaitFile(window.OpenSessionFile(Path.Combine(Path.GetDirectoryName(output)!,"future.curvewarp"),_=>null));
        Check(window.Canvas.State==local && window.Undo.IsEnabled,"bad file preserves live session");
        AwaitFile(window.OpenSessionFile(sessionPath,_=>throw new Exception("already open")));
        Check(window.Canvas.State!=local && window.Canvas.State!.Pixels.SequenceEqual(local.Pixels) &&
            !window.Undo.IsEnabled && !window.Redo.IsEnabled && window.Canvas.ShowGrid &&
            window.Canvas.Selected==0 && window.Radius.Text=="240","reopen on current photo");
        var reopenedFull=Path.ChangeExtension(output,"reopened.png");
        AwaitFile(window.SaveFull(reopenedFull));
        Check(fullPixels.SequenceEqual(PhotoExport.Decode(PhotoFile.Load(reopenedFull),default)),"reopened final pixels");
        Press(window.FullRadius);
        Press(window.Undo);
        Check(window.Canvas.State!.Pixels.SequenceEqual(local.Pixels),"new history after reopen");
        window.ClearSession();
        AwaitFile(window.OpenSessionFile(sessionPath,_=>Path.Combine(Path.GetDirectoryName(output)!,"input.png")));
        Check(window.Canvas.State==null && window.Status.Text.Contains("does not match"),"incompatible photo warning");
        AwaitFile(window.OpenSessionFile(sessionPath,_=>Path.Combine(Path.GetDirectoryName(output)!,"large.jpg")));
        Check(window.Canvas.State!=null && window.Canvas.State.Pixels.SequenceEqual(local.Pixels),window.Status.Text);
        Press(window.Draw);
        window.AddAnchor(new(120,510));
        window.AddAnchor(new(830,520));
        var unfinished=Path.ChangeExtension(output,"unfinished.curvewarp");
        AwaitFile(window.SaveSessionFile(unfinished));
        window.ClearSession();
        AwaitFile(window.OpenSessionFile(unfinished,_=>Path.Combine(Path.GetDirectoryName(output)!,"large.jpg")));
        Check(window.CanFinish && window.Canvas.Draft!.Parts.Length==1,"resume drawing");
        PressKey(Key.Enter);
        var justBound=window.Canvas.State;
        MenuItem? ContinueAt(Point point) => window.AnchorMenu(window.Canvas.View.Screen(point))?
            .Items.OfType<MenuItem>().SingleOrDefault(i=>Equals(i.Header,"Continue drawing"));
        void ExtendAt(Point point)
        {
            var item=ContinueAt(point)!;
            item.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));
            Check(window.CanFinish && !window.BindDraft.IsEnabled,"resume at endpoint");
        }
        ExtendAt(new(120,510));
        RoutedKey(Key.Back,true,window.Canvas);
        Check(window.Canvas.First==new Point(830,520) && window.Canvas.Draft==null,"remove resumed endpoint");
        window.AddAnchor(new(90,480));
        Check(window.Canvas.Draft!.Parts[0].D==new Point(830,520) && window.Canvas.First==new Point(90,480),
            "continue from remaining point in the original direction");
        PressKey(Key.Escape);
        Check(window.Canvas.State==justBound && window.Canvas.Draft==null,"cancel restores automatic binding");
        ExtendAt(new(830,520));
        window.DrawClick(new(950,540),1);
        var lastSquare=window.Canvas.View.Screen(new(950,540));
        window.UpdatePointer(lastSquare+new Point(5,0));
        Check(window.Canvas.Guide!=null && window.Canvas.Cursor==Cursors.Cross,"outside the square still previews a short segment");
        var insideSquare=lastSquare+new Point(4,-4);
        window.UpdatePointer(insideSquare);
        Check(window.Canvas.Guide==null && window.Canvas.Cursor==CanvasCursors.Finish,"finish cursor inside the last square");
        window.DrawClick(window.Canvas.View.Image(insideSquare),1,Mod.Shift);
        Drain();
        Check(window.Canvas.State!.Features.Length==2 && window.Canvas.State.Features[^1].Path.Parts.Length==2,
            "single click inside last square finishes extension without an extra anchor");
        foreach (var endPoint in new[]{new Point(120,510),new Point(950,540)})
        {
            var menu=window.AnchorMenu(window.Canvas.View.Screen(endPoint));
            Check(menu!=null && !menu.Items.OfType<MenuItem>().Any(i=>Equals(i.Header,"Remove anchor")),
                "bound endpoints omit removal");
        }
        Press(window.Undo);
        Check(ContinueAt(new(830,520))==null,"no extension at interior join");
        window.InsertAnchor(0,.5);
        var originalTrace=window.Canvas.Draft!;
        ExtendAt(new(120,510));
        window.UpdatePointer(window.Canvas.View.Screen(new(50,470)));
        Check(window.Canvas.Guide?.Start==new Point(120,510),"guide starts at selected endpoint");
        window.DrawClick(new(80,490),1,Mod.Shift);
        Check(window.Canvas.First==new Point(90,480) && window.HandleShortcut(Key.Back,0),
            "Shift extends from first endpoint");
        window.AddAnchor(new(90,490));
        window.AddAnchor(new(50,470));
        Shortcut(Key.Z);
        Check(window.Canvas.First==new Point(90,490),"undo one prepended anchor");
        Check(window.HandleShortcut(Key.Back,0) && window.Canvas.Draft==originalTrace,"backspace restores original joins");
        Check(window.HandleShortcut(Key.Back,0) && window.Canvas.First==originalTrace.Parts[1].A,
            "backspace trims the resumed end");
        window.AddAnchor(new(75,480));
        PressKey(Key.Escape);
        Check(window.Canvas.Draft==originalTrace && window.BindDraft.IsEnabled,"cancel extension");
        ExtendAt(new(120,510));
        window.AddAnchor(new(90,490));
        var extended=window.Canvas.Draft!;
        Check(extended.Parts.Skip(1).SequenceEqual(originalTrace.Parts) &&
            extended.Mode(2)==Tangent.Smooth,"preserve existing joins and cubics");
        var extending=Path.ChangeExtension(output,"extending.curvewarp");
        AwaitFile(window.SaveSessionFile(extending));
        Press(window.SelectTool);
        Shortcut(Key.Z);
        Check(window.Canvas.Draft==originalTrace,"undo extension as one edit");
        Shortcut(Key.Y);
        Check(window.Canvas.Draft==extended,"redo extension");
        Check(!window.HandleShortcut(Key.Back,0) && window.Canvas.Draft==extended,"ignore after finish");
        window.ClearSession();
        AwaitFile(window.OpenSessionFile(extending,_=>Path.Combine(Path.GetDirectoryName(output)!,"large.jpg")));
        Check(window.BindDraft.IsEnabled && EditHistory.Same(window.Canvas.Draft,extended) &&
            ContinueAt(new(90,490))!=null,"reopen extended trace");
        Press(window.BindDraft);
        Check(window.Canvas.State!.Features.Length==2 && window.Canvas.State.Pixels.SequenceEqual(local.Pixels),
            "finish resumed trace without jump");
        Press(WorkspaceTrial.CurveLock(window,window.Canvas.Selected));
        Press(WorkspaceTrial.CurveLock(window,window.Canvas.Selected));
        Press(window.Undo);
        Press(window.Redo);
        ExtendAt(new(950,540));
        Check(!window.DrawProtection.IsEnabled && window.Draw.IsEnabled,"resume protection after unbind redo");
        Press(window.Draw);
        PressKey(Key.Escape);
        ExtendAt(new(950,540));
        window.DrawClick(new(1050,560),1);
        window.DrawClick(new(1050,560),2);
        Drain();
        Check(window.Canvas.State!.Features[^1].Protected &&
            window.Canvas.State.Features[^1].Path.Parts[^1].D==new Point(1050,560) &&
            !window.Directions.IsEnabled,"finish unbound protection after cancelled tool change");
        window.ClearSession();
        Check(window.Canvas.State==null && !window.Undo.IsEnabled && !window.ApplyPreview.IsEnabled &&
            !window.GridButton.IsEnabled,"cancel session");
        window.Close();
    }
}
