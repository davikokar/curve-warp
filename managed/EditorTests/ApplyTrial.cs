using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using CurveWarp.Desktop;
using CurveWarp.Editing;
using CurveWarp.Imaging;
using P=CurveWarp.Geometry.Point;

// Runs only in the isolated EditorTests executable beside a simulated filter.
internal static class ApplyTrial
{
    private static void Check(bool ok,string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static int Run(string[] args)
    {
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(100) };
        timer.Tick+=async (_,_)=>{
            if (app.MainWindow is not Editor { IsVisible:true } window) return;
            timer.Stop();
            try { await Exercise(window); }
            catch (Exception ex) { Console.Error.WriteLine(ex); app.Shutdown(2); }
        };
        app.Startup+=(_,_)=>{ PhotoshopSession.Run(app,args); timer.Start(); };
        int result=app.Run();
        Console.WriteLine($"Editor trial peak including reference: {System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
        return result;
    }

    private static async Task Exercise(Editor window)
    {
        var canvas=window.Canvas;
        var apply=window.HostApply;
        var photo=canvas.State!.Photo;
        int w=photo.Width,h=photo.Height;
        void Press(Button b)
        {
            Check(b.IsEnabled,"Disabled "+b.Content);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Check(!apply.IsEnabled && !window.DiagnosticTools.IsVisible && !window.FullExport.IsEnabled,"Host boundary");
        async Task Bind(double y,bool protect)
        {
            window.AddAnchor(new(w*.2,y));
            window.AddAnchor(new(w*.8,y));
            Press(window.Finish);
            Press(protect ? window.Guard : window.BindButton);
            await window.Pending;
            Check(!apply.IsEnabled && canvas.State!.Map.Identity,"Binding must be identity");
        }
        if (w==1537)
        {
            await Bind(h*.75,true);
            Press(window.Draw);
        }
        await Bind(h*.4,false);
        var middle=canvas.View.Screen(new(w*.5,h*.4));
        Check(window.BeginDrag(middle),"Grab target");
        window.UpdateDrag(middle+new P(0,8)*canvas.View.Scale,ModifierKeys.Control);
        Check(!apply.IsEnabled,"Apply during drag");
        window.EndDrag();
        await window.Pending;
        Check(apply.IsEnabled && !canvas.Invalid,window.Status.Text);
        Press(window.Undo);
        await window.Pending;
        Check(!apply.IsEnabled,"Undo must disable Apply");
        Press(window.Redo);
        await window.Pending;
        Check(apply.IsEnabled,"Redo must re-enable Apply");
        var state=canvas.State!;
        if (w==1537)
        {
            window.MethodPicker.SelectedIndex=1;
            window.AntiAlias.IsChecked=false;
            window.Radius.Text="invalid";
            Check(!apply.IsEnabled,"Uncommitted radius");
            window.Radius.Text="Full";
            Check(apply.IsEnabled,"Restored radius");
            Press(window.GridButton);
        }
        var method=(Interpolation)window.MethodPicker.SelectedIndex;
        bool aa=window.AntiAlias.IsChecked==true;
        // Recreate the same correction using the file workflow and export a lossless reference.
        var desktop=new Session(PhotoFile.Load("original.png"));
        foreach (var feature in state.Features) desktop=desktop.Bind(feature.SourcePath,feature.Protected);
        int index=state.Features.Length-1;
        desktop=desktop.Edit(index,state.Features[index].Path);
        PhotoExport.Save(desktop,"reference.png",default,_=>{},method,aa);
        if (w==1537)
        {
            var cancelled=window.ApplyToHost();
            Check(!apply.IsEnabled && !window.Draw.IsEnabled,"Editing during Apply");
            Press(window.Discard);
            await cancelled;
            Check(apply.IsEnabled && window.CompletedOutput==null && canvas.State==state,"Retry after cancellation");
        }
        Console.WriteLine($"Apply trial {w} x {h}: requesting full resolution");
        Press(apply);
    }
}
