using System.IO;
using System.Text.Json;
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
    private sealed record Reference(Trace Source,Trace Target,Interpolation Method,bool AntiAlias);

    internal static void ExportReference()
    {
        var edit=JsonSerializer.Deserialize<Reference>(File.ReadAllBytes("edit.json"))!;
        var desktop=new Session(PhotoFile.Load("original.png")).Bind(edit.Source).Edit(0,edit.Target);
        PhotoExport.Save(desktop,"reference.png",default,_=>{},edit.Method,edit.AntiAlias);
    }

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
        if (w<2000)
        {
            await window.ColorsPending;
            await ZoomTrial.Run(window);
            Check(!apply.IsEnabled,"Zoom must not enable Apply");
        }
        async Task Bind(double y,bool protect)
        {
            Press(protect ? window.DrawProtection : window.Draw);
            window.AddAnchor(new(w*.2,y));
            Check(!apply.IsEnabled && apply.ToolTip.ToString()!.Contains("trace"),"Unfinished trace explanation");
            window.AddAnchor(new(w*.8,y));
            Check(window.HandleShortcut(Key.Enter,0),"Finish captured curve");
            await window.Pending;
            Check(!apply.IsEnabled && canvas.State!.Map.Identity,"Binding must be identity");
        }
        if (photo.Depth==16 && w<2000)
        {
            for (int i=0;i<=32768;i++)
                Check(RgbCapture.Pack(RgbCapture.Expand((ushort)i))==i,"Host identity");
            try { RgbCapture.Expand(32769); throw new Exception("Invalid word accepted"); }
            catch (InvalidDataException) {}
            await window.ColorsPending;
            Check(window.ViewShortcut(Key.D1,ModifierKeys.Control),"Actual size");
            await window.InspectionPending;
            Check(window.InspectionPixels is ushort[] && canvas.Detail!=null,"Missing native depth inspection");
            Check(window.ViewShortcut(Key.F,ModifierKeys.Control),"Fit");
        }
        if (w==1537)
        {
            await Bind(h*.75,true);
        }
        await Bind(h*.4,false);
        Check(apply.ToolTip.ToString()!.Contains("target"),"Identity explanation");
        var middle=canvas.View.Screen(new(w*.5,h*.4));
        Check(window.BeginDrag(middle),"Grab target");
        window.UpdateDrag(middle+new P(0,8)*canvas.View.Scale,ModifierKeys.Control);
        Check(!apply.IsEnabled,"Apply during drag");
        window.EndDrag();
        await window.Pending;
        Check(apply.IsEnabled && !canvas.Invalid,window.Status.Text);
        Check(window.HandleShortcut(Key.Z,ModifierKeys.Control),"Undo drag");
        Check(window.HandleShortcut(Key.Z,ModifierKeys.Control,true),"Repeated undo");
        await window.Pending;
        Check(!apply.IsEnabled,"Undo must disable Apply");
        Check(window.HandleShortcut(Key.Y,ModifierKeys.Control),"Redo drag");
        await window.Pending;
        Check(apply.IsEnabled,"Redo must re-enable Apply");
        var state=canvas.State!;
        if (w==1537)
        {
            window.Close();
            Check(window.IsVisible && window.LeavePrompt.IsVisible && !window.LeaveSave.IsVisible &&
                !apply.IsEnabled,"Protect accidental Photoshop close");
            Press(window.LeaveCancel);
            await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Background);
            Check(apply.IsEnabled && canvas.State==state && window.CompletedOutput==null,"Cancel Photoshop close");
            window.MethodPicker.SelectedIndex=1;
            window.AntiAlias.IsChecked=false;
            Check(window.HandleShortcut(Key.Z,ModifierKeys.Control) && window.AntiAlias.IsChecked==true &&
                window.MethodPicker.SelectedIndex==1 && window.HandleShortcut(Key.Z,ModifierKeys.Control) &&
                window.MethodPicker.SelectedIndex==0 && canvas.State==state && apply.IsEnabled,"Apply sampling Undo");
            Check(window.HandleShortcut(Key.Y,ModifierKeys.Control) && window.MethodPicker.SelectedIndex==1 &&
                window.HandleShortcut(Key.Y,ModifierKeys.Control) && window.AntiAlias.IsChecked==false &&
                canvas.State==state && apply.IsEnabled,"Apply sampling Redo");
            foreach (var text in new[]{"99","invalid"})
            {
                window.Radius.Focus();
                window.Radius.Text=text;
                Check(!window.HandleShortcut(Key.F,0) && !window.HandleShortcut(Key.Space,0) &&
                    !window.HandleShortcut(Key.Z,ModifierKeys.Control) && !window.Undo.IsEnabled,"Radius keyboard focus");
                Check(!apply.IsEnabled && window.Status.Text.Contains("Esc"),"Uncommitted radius");
                await window.ApplyToHost();
                Check(window.CompletedOutput==null && canvas.State==state,"Pending Apply changed session");
                Check(window.HandleShortcut(Key.Escape,0) && window.Radius.Text=="Full","Radius revert");
                Check(apply.IsEnabled && !window.SaveSession.IsEnabled && !window.FullExport.IsEnabled &&
                    !window.ApplyPreview.IsEnabled,"Restored host-only output");
            }
            Press(window.GridButton);
        }
        var method=(Interpolation)window.MethodPicker.SelectedIndex;
        bool aa=window.AntiAlias.IsChecked==true;
        // The repeat trial measures the host alone. Replay its exact edit after both exits.
        if (Environment.GetEnvironmentVariable("CURVE_WARP_TEST_REAPPLY")=="1")
        {
            var feature=state.Features.Single();
            Check(photo.Depth==16 && !feature.Protected,"Expected one RGB16 correction");
            var edit=new Reference(feature.SourcePath,feature.Path,method,aa);
            File.WriteAllBytes("edit.json",JsonSerializer.SerializeToUtf8Bytes(edit));
            Press(apply);
            return;
        }
        // Recreate the same correction using the file workflow and export a lossless reference.
        var desktop=new Session(PhotoFile.Load("original.png"));
        Check(desktop.Photo.Depth==photo.Depth,"Wrong Photoshop capture depth");
        foreach (var feature in state.Features) desktop=desktop.Bind(feature.SourcePath,feature.Protected);
        int index=state.Features.Length-1;
        desktop=desktop.Edit(index,state.Features[index].Path);
        PhotoExport.Save(desktop,"reference.png",default,_=>{},method,aa);
        if (w==1537)
        {
            var cancelled=window.ApplyToHost();
            Check(!apply.IsEnabled && !window.Draw.IsEnabled,"Editing during Apply");
            Press(window.CancelOperation);
            await cancelled;
            Check(apply.IsEnabled && window.CompletedOutput==null && canvas.State==state,"Retry after cancellation");
        }
        Console.WriteLine($"Apply trial {w} x {h}: requesting full resolution");
        Press(apply);
    }
}
