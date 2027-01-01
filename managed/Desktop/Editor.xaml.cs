using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Editing;
using CurveWarp.Imaging;
using CurveWarp.Deformation;
using CurveWarp.Geometry;
using Microsoft.Win32;
using P=CurveWarp.Geometry.Point;
using Trace=CurveWarp.Editing.Trace;

namespace CurveWarp.Desktop;

public partial class Editor : Window
{
    private record Frame(Session State,BitmapSource Image,Feature? AutoBound=null);
    private record Drag(Trace Start,Control? Id,P Down,Frame Before);
    private readonly PreviewQueue<Frame> queue=new();
    internal Task Pending => queue.Drain;
    private Drag? drag;
    private readonly EditHistory history=new(),anchors=new();
    private Frame? adjacent,transaction;
    private int priorSelection=-1;
    private EditState? continuation;
    private Frame? pausedBinding;
    private int pausedIndex;
    private string? draftName;
    private bool extendStart;
    private bool DrawingNew => drawing && (continuation==null || Canvas.Draft==null);
    private P? DrawingTip => Canvas.Draft is { } path
        ? (extendStart ? path.Parts[0].A : path.Parts[^1].D) : Canvas.First;
    private bool restoring;
    private EditHistory Navigation => drawing && (continuation!=null || anchors.CanUndo || anchors.CanRedo) ? anchors : history;
    private P? pan;
    private bool drawing,drawingProtection,fit=true,busy,loading;
    private Session? State => Canvas.State;
    private Trace? Active => Canvas.Draft ?? (Canvas.Selected>=0 ? State!.Features[Canvas.Selected].Path : null);
    private bool Editable => Canvas.Selected<0 || State!.Features[Canvas.Selected] is { Visible:true,Protected:false };
    private P Center => new(Canvas.ActualWidth/2,Canvas.ActualHeight/2);
    private readonly RgbCapture? capture;
    private readonly bool inspectionOnly;

    internal Editor(RgbCapture input,bool edit=false) : this()
    {
        capture=input;
        inspectionOnly=!edit;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        FilePanel.Visibility=Visibility.Collapsed;
        Canvas.AllowDrop=false;
        if (edit)
        {
            HostApply.Visibility=Visibility.Visible;
            ReturnToHost.Content="Discard and return";
            ReturnToHost.ToolTip="Discard all preview edits and return to Photoshop without changes.";
        }
        else
        {
            // Inspection has no editing sidebar. Keep display and zoom controls accessible.
            HostActions.Children.Remove(ReturnToHost);
            HeaderActions.Children.Add(ReturnToHost);
            HostActions.Children.Remove(HostAbout);
            HeaderActions.Children.Add(HostAbout);
            ViewHeader.Children.Remove(ColorButton);
            HeaderActions.Children.Add(ColorButton);
            ZoomPanel.Children.Remove(ZoomHeader);
            HeaderActions.Children.Add(ZoomHeader);
            ZoomPanel.Children.Remove(ZoomTools);
            ZoomSelection.Visibility=Visibility.Collapsed;
            ZoomTools.Columns=2;
            HeaderActions.Children.Add(ZoomTools);
            EditingTools.Visibility=CurveTools.Visibility=Visibility.Collapsed;
            HelpButton.Visibility=Visibility.Collapsed;
        }
        ReturnToHost.Visibility=HostAbout.Visibility=Visibility.Visible;
        var photo=input.Photo;
        SetPhoto(new Session(photo),PhotoFile.Bitmap(photo,photo.Original),"Photoshop");
        Title=$"Curve Warp — Photoshop · {photo.Width} × {photo.Height} px · RGB8 "+
            (edit ? "preview only · Discard returns without changes" : "inspection");
        Refresh(edit ? "Choose Draw line or Draw protection. Discard returns without changes."
            : "Read-only · Wheel to zoom, right-drag to pan. Ctrl+1 for full resolution. Esc returns to Photoshop.");
    }

    private void ShowAbout(object sender,RoutedEventArgs e) =>
        new AboutWindow(capture!=null) { Owner=this }.ShowDialog();

    internal byte DiagnosticMode { get; private set; }

    private void RunDiagnostic(object sender,RoutedEventArgs e)
    {
        if (capture==null || !DiagnosticTools.IsVisible || Disposable.IsChecked!=true) return;
        DiagnosticMode=(byte)(sender==TestCopy ? 1 : sender==TestInvert ? 2 : sender==TestCancel ? 3 : 4);
        Close();
    }

    private void CloseInspection(object sender,RoutedEventArgs e) => CloseWithoutSaving();

    // M6b.1 has no photograph. Do not wire standalone commands or shortcuts.
    internal Editor(string details)
    {
        InitializeComponent();
        Deactivated-=DeactivateEditor;
        Title="Curve Warp — Photoshop · "+details;
        MinWidth=480;
        MinHeight=260;
        Width=560;
        Height=310;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var panel=new PhotoshopPanel(details);
        Content=panel;
        Loaded+=(_,_)=>panel.CancelButton.Focus();
        PreviewKeyDown+=(_,e)=>{
            if (e.Key==Key.Escape) { e.Handled=true; Close(); }
        };
    }

    public Editor()
    {
        InitializeComponent();
        InitializeShortcuts();
        InitializeColors();
        MethodPicker.ItemsSource=new[]{"Bicubic (Catmull–Rom)","Bilinear","Mitchell–Netravali","Lanczos 3"};
        MethodPicker.SelectedIndex=0;
        MethodPicker.SelectionChanged+=(_,_)=>ChangeSampling();
        AntiAlias.Checked+=(_,_)=>ChangeSampling();
        AntiAlias.Unchecked+=(_,_)=>ChangeSampling();
        PreviewMouseDown+=(_,_)=>{ if (nameEditor is { IsMouseOver:false }) FinishRename(); };
        AddHandler(PreviewKeyDownEvent,new KeyEventHandler(KeyPressed),true);
        AddHandler(PreviewKeyUpEvent,new KeyEventHandler(KeyReleased),true);
        Activated+=(_,_)=>{ if (!IsKeyboardFocusWithin) Canvas.Focus(); };
        RenderOptions.SetBitmapScalingMode(Canvas,BitmapScalingMode.HighQuality);
        Closing+=ProtectWindowClose;
        Closed+=(_,_)=>{ queue.Cancel(); StopPreparation(); sessionWork?.Cancel(); StopInspection(); };
        DpiChanged+=(_,_)=>Refresh();
        Refresh();
    }

    private bool Idle => !loading && !busy && drag==null && pan==null && !Canvas.Compare && referenceDrag<0;

    private void Refresh(string? message=null,bool error=false)
    {
        bool idle=Idle;
        bool canEdit=idle && State!=null && Canvas.References==null;
        bool ready=canEdit && !RadiusPending;
        OpenPhoto.IsEnabled=OpenSession.IsEnabled=idle;
        bool chooseTool=ready && !inspectionOnly && (drawing || Canvas.Draft==null);
        Draw.IsEnabled=chooseTool && (!drawing || drawingProtection);
        DrawProtection.IsEnabled=chooseTool && (!drawing || !drawingProtection);
        SelectTool.IsEnabled=ready && !inspectionOnly && drawing;
        SelectTool.ToolTip=drawing && Canvas.First!=null && Canvas.Draft==null
            ? "Select · Discard the single point and return to selection."
            : "Select · Select and edit curves. Switch here before finishing to refine an unbound line.";
        Draw.Tag=drawing && !drawingProtection ? "ActiveTool" : null;
        DrawProtection.Tag=drawing && drawingProtection ? "ActiveTool" : null;
        SelectTool.Tag=!drawing && State!=null ? "ActiveTool" : null;
        HelpButton.IsEnabled=!loading && !busy && drag==null && pan==null && referenceDrag<0;
        bool draft=!drawing && Canvas.Selected<0 && Canvas.Draft!=null;
        BindDraft.IsEnabled=ready && draft;
        if (draft)
        {
            DraftLabel.Text=$"{List.Items.Count+1}    "+(draftName==null ? "Unbound" : draftName+" · Unbound");
            if (DraftRow.Visibility!=Visibility.Visible) CurveScroll.ScrollToBottom();
        }
        DraftRow.Visibility=draft ? Visibility.Visible : Visibility.Collapsed;
        InfluenceControls.IsEnabled=canEdit && Canvas.Selected>=0 && Editable && !State!.Features[Canvas.Selected].Unbound && Canvas.Draft==null;
        Directions.IsEnabled=InfluenceControls.IsEnabled && !RadiusPending;
        bool visible=Canvas.Selected>=0 && State!.Features[Canvas.Selected].Visible;
        FitButton.IsEnabled=ActualButton.IsEnabled=State!=null && !loading;
        ZoomSelection.IsEnabled=ready && !Canvas.Hidden && Active!=null && (Canvas.Selected<0 || visible);
        Sources.IsEnabled=!loading && State!=null && !Canvas.Compare;
        Sources.Tag=Canvas.ShowSources ? "ActiveTool" : null;
        GridButton.IsEnabled=Sources.IsEnabled;
        GridButton.Tag=Canvas.ShowGrid ? "ActiveTool" : null;
        Accuracy.Text=!Canvas.Compare && State is { Approximate:true } current
            ? $"Approximate · ≤ {Math.Ceiling(current.ErrorBound*100)/100:F2} original px":"";
        List.IsEnabled=ready && !drawing && Canvas.Draft==null;
        bool showDrawing=drawing && Canvas.First!=null;
        if (showDrawing!=(DrawingRow.Visibility==Visibility.Visible))
        {
            DrawingRow.Visibility=showDrawing ? Visibility.Visible : Visibility.Collapsed;
            if (showDrawing) CurveScroll.ScrollToBottom();
        }
        if (IsActive && Keyboard.FocusedElement==null) Canvas.Focus();
        UpdateTools(idle);
        if (capture!=null) OpenPhoto.IsEnabled=OpenSession.IsEnabled=false;
        Overlays.IsEnabled=!loading && State!=null && !Canvas.Compare && Canvas.References==null;
        Overlays.Tag=State!=null && !Canvas.Hidden ? "ActiveTool" : null;
        OriginalButton.IsEnabled=!loading && State!=null;
        OriginalButton.Tag=Canvas.Compare ? "ActiveTool" : null;
        Metadata.Visibility=Canvas.Compare?Visibility.Collapsed:Visibility.Visible;
        ComparisonHint.Visibility=Canvas.Compare?Visibility.Visible:Visibility.Collapsed;
        if (Canvas.Compare) ComparisonHint.Text=State?.Map.Identity==true
            ?"Original · No correction yet":"Uncorrected photo · Release to return";
        Zoom.Text=State==null?"":$"{Canvas.View.Scale*VisualTreeHelper.GetDpi(Canvas).DpiScaleX:P0}";
        UpdateInspection();
        AntiAlias.IsEnabled=MethodPicker.IsEnabled=idle && Canvas.References==null && !Canvas.Invalid && !RadiusPending;
        UpdateBaseline();
        UpdateCursor();
        if (message!=null)
        {
            Status.Text=message;
            Status.Foreground=error?Brushes.LightSalmon:Brushes.Gainsboro;
        }
        Canvas.InvalidateVisual();
    }

    private async void Open(object sender,RoutedEventArgs e)
    {
        if (capture!=null || !OpenPhoto.IsEnabled) return;
        var picker=new OpenFileDialog { Filter=PhotoFile.Filter };
        if (picker.ShowDialog(this)==true) await OpenPhotoFile(picker.FileName);
    }

    internal string? DroppedFile(IDataObject data,DragDropEffects allowed)
    {
        if (capture!=null || !allowed.HasFlag(DragDropEffects.Copy)) return null;
        try
        {
            if (data.GetData(DataFormats.FileDrop,false) is not string[] { Length:1 } paths ||
                paths[0] is not string path || !System.IO.Path.IsPathFullyQualified(path)) return null;
            bool accept=IsSessionPath(path) ? OpenSession.IsEnabled : OpenPhoto.IsEnabled && PhotoFile.SupportsPath(path);
            return accept ? path : null;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // The source can withdraw its data while the pointer is over the canvas.
            return null;
        }
    }

    private void FileDrag(object sender,DragEventArgs e)
    {
        var path=DroppedFile(e.Data,e.AllowedEffects);
        bool accept=path!=null;
        if (path!=null) DropText.Text=IsSessionPath(path) ? "Drop to open session" : "Drop to open photo";
        // An empty canvas already has a centered drop instruction.
        DropLabel.Visibility=State==null ? Visibility.Collapsed : Visibility.Visible;
        DropHint.Visibility=accept ? Visibility.Visible : Visibility.Collapsed;
        e.Effects=accept ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled=true;
    }

    private void FileDragLeave(object sender,DragEventArgs e) => DropHint.Visibility=Visibility.Collapsed;

    private async void FileDrop(object sender,DragEventArgs e)
    {
        DropHint.Visibility=Visibility.Collapsed;
        var path=DroppedFile(e.Data,e.AllowedEffects);
        e.Effects=path==null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled=true;
        if (path!=null) await OpenDroppedFile(path);
    }

    internal Task OpenDroppedFile(string path,Func<SessionFile,string?>? locate=null) =>
        IsSessionPath(path) ? OpenSavedSession(path,locate) : OpenPhotoFile(path);

    private async Task OpenPhotoFile(string path)
    {
        if (capture!=null || !OpenPhoto.IsEnabled || !await MayLeave()) return;
        await RunSessionWork(Work.Open,"Opening preview…",async token=>
        {
            var frame=await Task.Run(()=>
            {
                var photo=PhotoFile.Load(path,token);
                return new Frame(new Session(photo),PhotoFile.Bitmap(photo,photo.Original));
            },token);
            token.ThrowIfCancellationRequested();
            SetPhoto(frame.State,frame.Image,path);
            return "Choose Draw line or Draw protection in the Drawing panel.";
        });
    }

    internal void SetPhoto(Session session,BitmapSource original,string path)
    {
        savedEdit=null;
        photoPath=path;
        string name=System.IO.Path.GetFileName(path);
        Title="Curve Warp";
        queue.Cancel();
        StopPreparation();
        history.Clear();
        anchors.Clear();
        drawing=drawingProtection=extendStart=false;
        continuation=null;
        priorSelection=-1;
        adjacent=transaction=pausedBinding=null;
        draftName=null;
        restoring=busy=false;
        ResetInput();
        List.SelectedIndex=-1;
        Canvas.Selected=-1;
        Canvas.First=null;
        Canvas.Draft=null;
        Canvas.References=null;
        Canvas.ShowGrid=Canvas.ShowSources=Canvas.Hidden=Canvas.Invalid=false;
        List.Items.Clear();
        Canvas.State=session;
        Canvas.Original=Canvas.Preview=original;
        ResetColors();
        CheckMonitor(true);
        var p=session.Photo;
        Metadata.Text=$"{p.Format}   {name}   {p.Width} × {p.Height}   ·   {(p.HasAlpha ? "RGBA8" : "RGB8")} preview {p.RasterWidth} × {p.RasterHeight}";
        Fit(this,new RoutedEventArgs());
        if (!inspectionOnly) Canvas.Focus();
        savedEdit=CurrentEdit();
        UpdateUnsavedTitle();
    }

    private void ShowFrame(Frame frame)
    {
        if (preparation?.State!=frame.State) StopPreparation();
        Canvas.State=frame.State;
        Canvas.Preview=frame.Image;
    }

    private void Fit(object sender,RoutedEventArgs e)
    {
        if (State==null) return;
        fit=true;
        Canvas.View=Viewport.Fit(Center*2,new(State.Photo.Width,State.Photo.Height));
        Refresh();
    }

    private void Resize(object sender,SizeChangedEventArgs e)
    {
        if (fit) Fit(sender,e);
        else Refresh();
    }

    private void Actual(object sender,RoutedEventArgs e)
    {
        if (State==null || drag!=null || pan!=null) return;
        var photo=State.Photo;
        if (inspectionFailed) StopInspection(false);
        var view=Canvas.View.Zoom(Center,1/VisualTreeHelper.GetDpi(Canvas).DpiScaleX);
        // Retain the inspected point unless it would expose avoidable blank space.
        // Wheel zoom and free pan deliberately allow moving beyond the edges.
        static double Place(double origin,double spare) =>
            spare>=0 ? spare/2 : Math.Clamp(origin,spare,0);
        fit=false;
        Canvas.View=new(view.Scale,new(
            Place(view.Origin.X,Canvas.ActualWidth-photo.Width*view.Scale),
            Place(view.Origin.Y,Canvas.ActualHeight-photo.Height*view.Scale)));
        Refresh();
    }

    internal void ZoomTo(P pivot,double scale)
    {
        if (State==null || drag!=null || pan!=null) return;
        fit=false;
        Canvas.View=Canvas.View.Zoom(pivot,scale);
        Refresh();
    }

    private P Pointer(MouseEventArgs e)
    {
        var q=e.GetPosition(Canvas);
        return new(q.X,q.Y);
    }

    private void Wheel(object sender,MouseWheelEventArgs e) =>
        ZoomTo(Pointer(e),Canvas.View.Scale*Math.Pow(1.2,e.Delta/120.0));

    private void Toggle(object sender,RoutedEventArgs e)
    {
        if (!Overlays.IsEnabled || drag!=null) return;
        Canvas.Hidden=!Canvas.Hidden;
        Refresh(Canvas.Hidden?"Overlays hidden. Press Ctrl+H to resume editing.":"Overlays visible.");
    }

    private void Compare(object sender,MouseButtonEventArgs e)
    {
        if (comparisonKey!=Key.None) return;
        Canvas.Compare=e.RoutedEvent==PreviewMouseLeftButtonDownEvent;
        Refresh();
    }

    private void EndCompare(object sender,MouseEventArgs e)
    {
        if (comparisonKey!=Key.None) return;
        Canvas.Compare=false;
        Refresh();
    }

    internal void DeactivateEditor(object? sender,EventArgs e)
    {
        if (pan!=null) EndDrag();
        if (drag!=null) Cancel(this,new RoutedEventArgs());
        ReleaseViewKeys();
    }

    private void Start(object sender,RoutedEventArgs e) => StartDrawing(sender==DrawProtection);

    private void StartDrawing(bool protect=false)
    {
        if (!drawing)
        {
            priorSelection=Canvas.Selected;
            anchors.Clear();
            List.SelectedIndex=-1;
            Canvas.Selected=-1;
        }
        Canvas.Hidden=false;
        drawing=true;
        drawingProtection=protect;
        Canvas.Focus();
        Refresh(protect ? "Click the last point again, double-click or press Enter to protect the line." :
            "Click the last point again, double-click or press Enter to bind the line.");
    }

    private EditState EndDrawing()
    {
        var before=pausedBinding is { } bound ? Snapshot(bound.State,pausedIndex) :
            continuation==null ? Snapshot(State!,priorSelection) :
            continuation with { Method=Method,AntiAlias=AntiAlias.IsChecked==true };
        pausedBinding=null;
        drawing=false;
        continuation=null;
        extendStart=false;
        anchors.KeepSampling(history,before);
        anchors.Clear();
        return before;
    }

    internal bool CanFinish => drawing && Canvas.Draft!=null && Idle && Canvas.References==null && !RadiusPending;

    private void Complete()
    {
        FinishTrace();
        CaptureTrace(drawingProtection,automatic:true);
    }

    private void SelectMode(object sender,RoutedEventArgs e)
    {
        if (Canvas.Draft==null) Cancel(sender,e);
        else
        {
            FinishTrace();
            StartPreparation(State!,Canvas.Draft);
            Refresh("Refine the trace, then click the broken link to bind it.");
        }
        Canvas.Focus();
    }

    private void FinishTrace()
    {
        var before=EndDrawing();
        history.Record(before,Unbound());
    }

    private void SelectFeature(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (RadiusPending && List.SelectedIndex!=Canvas.Selected)
        {
            List.SelectedIndex=Canvas.Selected;
            Radius.Focus();
            Refresh(RadiusHint);
            return;
        }
        Canvas.Selected=List.SelectedIndex;
        Refresh(Canvas.Selected<0?"":!State!.Features[Canvas.Selected].Visible?"Curve hidden.":
            State.Features[Canvas.Selected].Unbound?"Unbound. Refine the trace without warping the photo.":
            Editable?"Drag the line to move the curve, or drag a square or circle to reshape it.":"Protected where you traced it.");
    }

    private void Cancel(object sender,RoutedEventArgs e)
    {
        if (sessionWork!=null)
        {
            sessionWork.Cancel();
            Refresh("Cancelling…");
            return;
        }
        if (Canvas.References!=null)
        {
            Canvas.References=null;
            referenceDrag=-1;
            Canvas.ReleaseMouseCapture();
            Refresh("Two-point straightening cancelled.");
            return;
        }
        queue.Cancel();
        bool binding=busy && !restoring && transaction==null;
        busy=false;
        if (restoring)
        {
            restoring=false;
            history.Cancel();
            Refresh("History change cancelled.");
            return;
        }
        if (binding)
        {
            Refresh("Capture cancelled. The trace is still editable.");
            return;
        }
        if (transaction!=null) ShowFrame(transaction);
        transaction=null;
        if (drag!=null)
        {
            ShowFrame(drag.Before);
            Canvas.Draft=Canvas.Selected<0?drag.Start:null;
            drag=null;
        }
        else
        {
            if (!drawing && Canvas.Selected<0 && Canvas.Draft!=null)
            {
                StopPreparation();
                history.DiscardTrace();
            }
            var bound=pausedBinding;
            var restore=drawing ? EndDrawing() : null;
            anchors.Clear();
            Canvas.Draft=restore?.Draft;
            draftName=restore?.DraftName;
            Canvas.First=restore?.First;
            drawingProtection=restore?.ProtectDraft ?? false;
            if (bound!=null) DisplayFeatures(bound,pausedIndex);
            else if (restore!=null) List.SelectedIndex=restore.Selected;
            if (Canvas.Draft!=null) StartPreparation(State!,Canvas.Draft);
        }
        pan=null;
        Canvas.Invalid=false;
        Canvas.ReleaseMouseCapture();
        Refresh("Cancelled.");
    }

    private Interpolation lastMethod=Interpolation.CatmullRom;
    private bool lastAntiAlias=true,settingSampling;

    private EditState Snapshot(Session state,int selected) =>
        new(state.Capture(),selected,Method:Method,AntiAlias:AntiAlias.IsChecked==true);

    private EditState Unbound() => Snapshot(State!,-1) with
        { Draft=Canvas.Draft,First=Canvas.First,Drawing=drawing,ProtectDraft=drawingProtection,DraftName=draftName };

    private void ChangeSampling()
    {
        if (settingSampling) return;
        if (State!=null && !loading)
        {
            var after=Unbound() with { Selected=Canvas.Selected };
            var before=after with { Method=lastMethod,AntiAlias=lastAntiAlias };
            (drawing ? anchors : history).Record(before,after);
        }
        lastMethod=Method;
        lastAntiAlias=AntiAlias.IsChecked==true;
        Refresh();
    }

    private void RestoreSampling(Interpolation method,bool antiAlias)
    {
        settingSampling=true;
        try
        {
            MethodPicker.SelectedIndex=(int)method;
            AntiAlias.IsChecked=antiAlias;
            lastMethod=method;
            lastAntiAlias=antiAlias;
        }
        finally { settingSampling=false; }
    }

    private void Revert(object sender,RoutedEventArgs e) => Navigate(false);
    private void Repeat(object sender,RoutedEventArgs e) => Navigate(true);

    private void Navigate(bool redo)
    {
        queue.Cancel();
        if (busy && !restoring)
        {
            // A released drag may still be solving. Undo retracts that
            // transaction without also consuming the preceding command.
            if (transaction!=null) ShowFrame(transaction);
            transaction=null;
            if (Canvas.Selected>=0) Canvas.Draft=null;
            Canvas.Invalid=busy=false;
            if (!redo) { Refresh("Pending edit cancelled."); return; }
        }
        var navigation=Navigation;
        var destination=navigation.Move(redo);
        var current=new Frame(State!,Canvas.Preview!);
        void Publish(Frame frame)
        {
            navigation.Confirm();
            if (current.State!=frame.State) adjacent=current;
            restoring=busy=Canvas.Invalid=false;
            RestoreSampling(destination.Method,destination.AntiAlias);
            drawing=destination.Drawing;
            // Anchor undo keeps the active tool. Finished drafts remember their own role.
            if (!drawing) drawingProtection=destination.ProtectDraft;
            Canvas.Draft=destination.Draft;
            draftName=destination.DraftName;
            Canvas.First=destination.First;
            DisplayFeatures(frame,destination.Selected);
            if (!drawing && Canvas.Selected<0 && Canvas.Draft!=null)
                StartPreparation(frame.State,Canvas.Draft);
            else if (preparation?.Draft!=null) StopPreparation();
            Refresh(redo?"Change redone.":"Change undone.");
        }
        var saved=destination.Session;
        if (current.State.Capture()==saved) Publish(current);
        else if (adjacent?.State.Capture()==saved) Publish(adjacent);
        else if (saved.Map.Identity || saved.Map==current.State.Map)
            Publish(new(saved.Restore(current.State),saved.Map.Identity?Canvas.Original!:current.Image));
        else
        {
            restoring=busy=true;
            Refresh("Restoring preview…");
            queue.Submit(token=>
            {
                var restored=saved.Restore(current.State,token);
                return new(restored,PreviewBitmap(restored,token));
            },Publish,ex=>{
                navigation.Cancel();
                restoring=busy=false;
                Refresh($"History unchanged. {Guidance.Edit(ex)}",true);
            });
        }
    }

    // A speculative bind lives only on a private fork. The real Bind still validates
    // the trace and publishes immediately, independently of numerical preparation.
    private record Preparation(Session State,Trace? Draft,CancellationTokenSource Stop,Task<Session?> Work);
    private Preparation? preparation;
    internal Task<Session?>? PendingPreparation => preparation?.Work;

    private void StopPreparation()
    {
        if (preparation==null) return;
        preparation.Stop.Cancel();
        preparation.Stop.Dispose();
        preparation=null;
    }

    private void StartPreparation(Session state,Trace? draft)
    {
        var name=draftName;
        var previous=PendingPreparation;
        StopPreparation();
        var stop=new CancellationTokenSource();
        var token=stop.Token;
        async Task<Session?> Prepare()
        {
            // Factorization itself cannot be interrupted. Limit speculative work to one at a time.
            if (previous!=null) await previous.ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                var bound=draft==null ? state : state.Bind(draft,token:token,name:name);
                return bound.PrepareEdit(token);
            }
            catch (Exception ex)
            {
                // The normal edit path retries and reports any real solver error.
                if (!token.IsCancellationRequested) Debug.WriteLine(ex);
                return null;
            }
        }
        preparation=new(state,draft,stop,Task.Run(Prepare));
    }

    private void Bind(object sender,RoutedEventArgs e) => CaptureTrace(false);

    private void CaptureTrace(bool protect,bool automatic=false)
    {
        var path=Canvas.Draft!;
        var state=State!;
        var image=Canvas.Preview!;
        var before=Unbound();
        busy=true;
        Refresh("Checking trace…");
        queue.Submit(t=>new(CheckSession(state.Bind(path,protect,t,before.DraftName)),image),frame=>
        {
            adjacent=new(state,image,automatic ? frame.State.Features[^1] : null);
            history.Record(before,Snapshot(frame.State,frame.State.Features.Length-1));
            if (!protect && preparation is { } ready && ready.State==state && ReferenceEquals(ready.Draft,path))
                preparation=ready with { State=frame.State,Draft=null };
            else if (frame.State.Features.Any(f=>!f.Protected && !f.Unbound))
                StartPreparation(frame.State,null);
            ShowFrame(frame);
            busy=false;
            drawingProtection=false;
            draftName=null;
            Canvas.Draft=null;
            Canvas.First=null;
            Canvas.Invalid=false;
            AddCurveRow(frame.State.Features[^1]);
            List.SelectedIndex=List.Items.Count-1;
            Refresh(protect?"Protected at its current position. Select a bound curve to keep editing.":"Bound. Drag the gold line to move the curve and warp the photo. Drag squares or circles to reshape it.");
        },ex=>{ busy=false; Canvas.Invalid=ex is not SessionLimitException; Refresh($"Binding failed. {Guidance.Edit(ex)} Trace retained.",true); });
    }

    private void Straighten(object sender,RoutedEventArgs e)
    {
        try
        {
            var direction=Enum.Parse<Direction>((string)((FrameworkElement)sender).Tag);
            Request(Active!.Straighten(direction));
        }
        catch (ArgumentException ex) { Refresh(ex.Message,true); }
    }

    private void CommitTarget(int id)
    {
        var before=transaction!;
        transaction=null;
        if (EditHistory.Same(before.State.Features[id].Path,State!.Features[id].Path))
        {
            ShowFrame(before);
            return;
        }
        adjacent=before;
        history.Record(Snapshot(before.State,id),Snapshot(State,id));
    }

    internal void Request(Trace path)
    {
        var state=State!;
        transaction??=new(state,Canvas.Preview!);
        int id=Canvas.Selected;
        Canvas.Draft=path;
        Canvas.Invalid=false;
        // While a drag solve runs, keep just the newest pointer geometry.
        // Mouse-up submits immediately and supersedes any active work.
        if (busy && drag!=null) { Refresh(); return; }
        bool ContinueDrag()
        {
            busy=false;
            if (drag==null || ReferenceEquals(path,Canvas.Draft)) return false;
            Request(Canvas.Draft!);
            return true;
        }
        busy=true;
        var timer=Stopwatch.StartNew();
        Refresh("Updating preview…");
        var image=Canvas.Preview!;
        var warm=!state.Features[id].Unbound && preparation is { Draft:null } p && p.State==state ? p.Work : null;
        queue.Submit(token=>
        {
            // Cancelling a pointer revision only cancels its wait, so mouse-up can reuse the work.
            var source=warm?.WaitAsync(token).GetAwaiter().GetResult() ?? state;
            var next=CheckSession(source.Edit(id,path,token));
            return new(next,next.Map==state.Map ? image : PreviewBitmap(next,token));
        },frame=>
        {
            // A validated frame for this active drag can advance the photo while
            // the overlay follows the pointer. Release and cancel invalidate its revision.
            ShowFrame(frame);
            if (ContinueDrag()) return;
            if (drag==null)
            {
                CommitTarget(id);
                Canvas.Draft=null;
            }
            var map=frame.State.Map;
            string warning=map.MinimumAreaRatio<.25 || map.MaximumAreaRatio>4
                ? "   ·   Strong local distortion. Inspect the photo at 100%." : "";
            Refresh($"Curve {id+1}   ·   {timer.Elapsed.TotalMilliseconds:F0} ms"+
                (frame.State.Approximate?"":$"   ·   maximum error bound {frame.State.ErrorBound:F4} px")+warning);
        },ex=>
        {
            if (ContinueDrag()) return;
            if (drag==null)
            {
                CommitTarget(id);
            }
            if (ex is SessionLimitException)
            {
                if (drag==null) Canvas.Draft=null;
                Canvas.Invalid=false;
                Refresh(ex.Message,true);
                return;
            }
            Canvas.Invalid=true;
            string reason=Guidance.Edit(ex,true);
            Refresh($"Curve {id+1} rejected. {reason} Last valid preview retained. Esc to clear.",true);
        });
    }

    private void Down(object sender,MouseButtonEventArgs e)
    {
        if (State==null || loading || Canvas.Compare || drag!=null || pan!=null || referenceDrag>=0) return;
        Canvas.Focus();
        P q=Pointer(e),p=Canvas.View.Image(q);
        if (!inspectionOnly && e.ChangedButton==MouseButton.Right && AnchorMenu(q) is { } menu)
        {
            e.Handled=true;
            menu.IsOpen=true;
            return;
        }
        if (PanGesture(e.ChangedButton))
        {
            if (Canvas.CaptureMouse()) BeginPan(q,e.ChangedButton);
            e.Handled=true;
            return;
        }
        if (RadiusPending) { Radius.Focus(); Refresh(RadiusHint); return; }
        if (inspectionOnly || busy || Canvas.Hidden) return;
        if (Canvas.References is { } refs)
        {
            if (e.ChangedButton!=MouseButton.Left) return;
            int nearest=(p-refs[0]).Length<(p-refs[1]).Length ? 0 : 1;
            if ((p-refs[nearest]).Length*Canvas.View.Scale<=12 && Canvas.CaptureMouse())
                referenceDrag=nearest;
            Refresh();
            return;
        }
        if (e.ChangedButton!=MouseButton.Left) return;
        if (drawing)
        {
            DrawClick(p,e.ClickCount,Keyboard.Modifiers);
            e.Handled=true;
            return;
        }
        if (BeginDrag(q) && !Canvas.CaptureMouse()) Cancel(sender,new RoutedEventArgs());
    }

    internal bool BeginDrag(P screen)
    {
        if (SelectionHit(screen) is not { } hit) return false;
        if (hit.Index>=0 && hit.Index!=Canvas.Selected) List.SelectedIndex=hit.Index;
        if (!Editable || Active is not Trace trace) return false;
        var p=Canvas.View.Image(screen);
        drag=new(trace,hit.Id,p,new(State!,Canvas.Preview!));
        Refresh();
        return true;
    }

    private bool InsidePhoto(P p) => State!=null && p.X>=0 && p.Y>=0 &&
        p.X<=State.Photo.Width && p.Y<=State.Photo.Height;

    internal void DrawClick(P p,int clickCount,ModifierKeys modifiers=0)
    {
        // Hit-test the visible square before Shift snapping. A lone point cannot finish.
        if (clickCount==1 && HitsDrawingTip(Canvas.View.Screen(p)))
        {
            if (CanFinish) Complete();
            return;
        }
        // The first press already placed the endpoint, even if the mouse drifted.
        if (clickCount==1 && DrawingPoint(p,modifiers) is P point) AddAnchor(point);
        else if (clickCount==2 && CanFinish && InsidePhoto(p))
            Complete();
    }

    internal void AddAnchor(P p)
    {
        if (!drawing || !InsidePhoto(p)) return;
        var before=Unbound();
        if (DrawingTip is P last)
        {
            if ((p-last).Length<1e-6) return;
            var next=Canvas.Draft?.Extend(p,extendStart) ??
                new Trace([extendStart ? Cubic.Line(p,last) : Cubic.Line(last,p)]);
            if (!AcceptDraft(next)) return;
            Canvas.Draft=next;
            Canvas.First=next.Parts[0].A;
        }
        else Canvas.First=p;
        anchors.Record(before,Unbound());
        Refresh();
    }

    private void RemoveLastAnchor()
    {
        var before=Unbound();
        var path=Canvas.Draft;
        if (path==null) Canvas.First=null;
        else if (path.Parts.Length==1)
        {
            Canvas.First=extendStart ? path.Parts[0].D : path.Parts[0].A;
            Canvas.Draft=null;
        }
        else
        {
            var shorter=path.Modes.IsEmpty
                ? new Trace(path.Parts.RemoveAt(extendStart ? 0 : path.Parts.Length-1))
                : path.Remove(extendStart ? 0 : path.Parts.Length);
            // Recover the original knots and tangent types only if the geometry still matches.
            Canvas.Draft=continuation?.Draft is { } original &&
                shorter.Parts.AsSpan().SequenceEqual(original.Parts.AsSpan()) ? original : shorter;
            Canvas.First=Canvas.Draft.Parts[0].A;
        }
        anchors.Record(before,Unbound());
        Refresh(Canvas.First==null ? "Point removed. Click to start again." :
            "Point removed. Click to continue from the previous point.");
    }

    private void Move(object sender,MouseEventArgs e)
    {
        var q=Pointer(e);
        if (pan!=null) MovePan(q);
        else if (referenceDrag>=0) PlaceReference(referenceDrag,Canvas.View.Image(q));
        else if (drag!=null) UpdateDrag(q,Keyboard.Modifiers);
        else UpdatePointer(q,Keyboard.Modifiers);
    }

    private void LeaveCanvas(object sender,MouseEventArgs e) => UpdatePointer(null);

    internal void PanBy(P delta)
    {
        fit=false;
        Canvas.View=Canvas.View.Pan(delta);
        Refresh();
    }

    internal void UpdateDrag(P screen,ModifierKeys modifiers)
    {
        if (drag==null) return;
        var delta=Canvas.View.Image(screen)-drag.Down;
        Trace trace;
        if (drag.Id is not Control id || modifiers.HasFlag(ModifierKeys.Control))
            trace=drag.Start.Transform(p=>p+delta);
        else trace=drag.Start.DragControl(id,delta,Canvas.Selected>=0 && !State!.Features[Canvas.Selected].Unbound,
            modifiers.HasFlag(ModifierKeys.Alt),modifiers.HasFlag(ModifierKeys.Shift));
        Canvas.Invalid=false;
        if (Canvas.Selected>=0) Request(trace);
        else if (AcceptDraft(trace)) { Canvas.Draft=trace; Refresh(); }
    }

    private void Up(object sender,MouseButtonEventArgs e)
    {
        if (!Canvas.IsMouseCaptured) return;
        if (referenceDrag>=0)
        {
            referenceDrag=-1;
            Canvas.ReleaseMouseCapture();
            Refresh();
            return;
        }
        if (pan!=null)
        {
            FinishPan(Pointer(e),e.ChangedButton);
            e.Handled=true;
            return;
        }
        if (e.ChangedButton!=MouseButton.Left) return;
        EndDrag();
    }

    internal void EndDrag()
    {
        if (drag!=null && Canvas.Selected<0)
        {
            history.Record(Unbound() with { Draft=drag.Start },Unbound());
            StartPreparation(State!,Canvas.Draft);
        }
        bool final=drag!=null && Canvas.Selected>=0 && Canvas.Draft!=null;
        pan=null;
        drag=null;
        Canvas.ReleaseMouseCapture();
        if (final) Request(Canvas.Draft!);
        else Refresh();
    }

    private void LostPointer(object sender,MouseEventArgs e)
    {
        referenceDrag=-1;
        pan=null;
        if (drag!=null) Cancel(sender,new RoutedEventArgs());
        Refresh();
    }

    private void KeyPressed(object sender,KeyEventArgs e)
    {
        if (!e.IsRepeat && e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl) UpdateCursor();
        if (HandleShortcut(e.Key,Keyboard.Modifiers,e.IsRepeat)) e.Handled=true;
    }

    internal bool HandleShortcut(Key key,ModifierKeys modifiers,bool repeat=false)
    {
        if (nameEditor!=null)
        {
            if (key is not (Key.Enter or Key.Escape)) return false;
            FinishRename(key==Key.Enter);
            Canvas.Focus();
            return true;
        }
        if (drawing && key==Key.Back && modifiers==ModifierKeys.Shift) modifiers=ModifierKeys.None;
        var action=Lookup(key,modifiers);
        var e=new RoutedEventArgs();
        if (leaveChoice!=null)
        {
            if (action!=Command.Escape) return false;
            if (!repeat) ResolveLeave(LeaveCancel,e);
            return true;
        }
        if (HelpPanel.Visibility==Visibility.Visible)
        {
            if (action is not (Command.Help or Command.Escape)) return false;
            if (!repeat) ToggleShortcuts(this,e);
            return true;
        }
        if (MethodPicker.IsDropDownOpen || action==Command.None) return false;
        if (inspectionOnly)
        {
            if (action!=Command.Escape)
                return (action is Command.Fit or Command.Actual) && ViewShortcut(key,modifiers,repeat);
            if (!repeat) Close();
            return true;
        }
        if (loading)
        {
            if (action!=Command.Escape || sessionWork==null) return false;
            if (!repeat) Cancel(this,e);
            return true;
        }
        if (RadiusPending && action==Command.Escape && !Canvas.Compare && !Canvas.ShowBaseline && pan==null)
        {
            if (!repeat) { ResetInput(); Canvas.Focus(); }
            return true;
        }
        if (Radius.IsKeyboardFocusWithin)
        {
            if (action==Command.Finish) { if (!repeat) CommitRadius(this,e); return true; }
            if (action==Command.Escape)
            {
                if (!repeat) { ResetInput(); Canvas.Focus(); }
                return true;
            }
            if (action is Command.Undo or Command.Redo or Command.Draw ||
                (modifiers & Ctrl)==0 && action!=Command.Help) return false;
        }
        if (ViewShortcut(key,modifiers,repeat)) return true;
        if (repeat) return true;
        switch (action)
        {
            case Command.Help when HelpButton.IsEnabled: ToggleShortcuts(this,e); break;
            case Command.Baseline when Baseline.IsEnabled: ShowBaseline(this,e); break;
            case Command.Save when SaveSession.IsEnabled || RadiusPending: StoreSession(this,e); break;
            case Command.Open when OpenPhoto.IsEnabled: Open(this,e); break;
            case Command.Restore when OpenSession.IsEnabled: LoadSession(this,e); break;
            case Command.Undo or Command.Redo: return HistoryKey(key);
            case Command.Overlays when Overlays.IsEnabled: Toggle(this,e); break;
            case Command.RemoveLastAnchor when drawing && Idle && Canvas.First!=null && !RadiusPending:
                RemoveLastAnchor();
                break;
            case Command.Delete: return DeleteAtPointer();
            case Command.Finish when Canvas.References!=null && TwoPoints.IsEnabled: ReferenceCommand(this,e); break;
            case Command.Finish when CanFinish: Complete(); break;
            case Command.Escape:
                if (pan!=null) { EndDrag(); ReleaseViewKeys(); }
                else if (Canvas.Compare || Canvas.ShowBaseline) ReleaseViewKeys();
                else if (busy || drawing || Canvas.Draft!=null || drag!=null || Canvas.References!=null) Cancel(this,e);
                else if (capture!=null && Canvas.First==null && State!.Features.Length==0 &&
                    !history.CanUndo && !history.CanRedo) Close();
                else return false;
                break;
            default: return false;
        }
        return true;
    }

    internal bool HistoryKey(Key key)
    {
        if (key==Key.Z && Undo.IsEnabled) Navigate(false);
        else if (key==Key.Y && Redo.IsEnabled) Navigate(true);
        else return false;
        return true;
    }

    private void KeyReleased(object sender,KeyEventArgs e)
    {
        if (e.Key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl) UpdateCursor();
        if (e.Key is Key.I or Key.LeftCtrl or Key.RightCtrl) HideBaseline(sender,e);
        if (ReleaseComparison(e.Key)) e.Handled=true;
    }
}
