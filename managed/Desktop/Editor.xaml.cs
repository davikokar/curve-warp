using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Editing;
using CurveWarp.Geometry;
using Microsoft.Win32;
using P=CurveWarp.Geometry.Point;
using Trace=CurveWarp.Editing.Trace;

namespace CurveWarp.Desktop;

public partial class Editor : Window
{
    private record Frame(Session State,BitmapSource Image);
    private record Drag(Trace Start,Control Id,P Down,Frame Before);
    private readonly PreviewQueue<Frame> queue=new();
    internal Task Pending => queue.Drain;
    private Drag? drag;
    private Frame? previousFrame,transaction;
    private P? pan;
    private bool drawing,fit=true,busy,loading;
    private Session? State => Canvas.State;
    private Trace? Active => Canvas.Draft ?? (Canvas.Selected>=0 ? State!.Features[Canvas.Selected].Path : null);
    private bool Editable => Canvas.Selected<0 || !State!.Features[Canvas.Selected].Protected;
    private P Center => new(Canvas.ActualWidth/2,Canvas.ActualHeight/2);

    public Editor()
    {
        InitializeComponent();
        RenderOptions.SetBitmapScalingMode(Canvas,BitmapScalingMode.HighQuality);
        Closed+=(_,_)=>queue.Cancel();
        Refresh();
    }

    private void Refresh(string? message=null,bool error=false)
    {
        bool idle=!loading && !busy && drag==null && pan==null && !Canvas.Compare;
        bool ready=idle && State!=null;
        Draw.IsEnabled=ready && Canvas.First==null && Canvas.Draft==null && !drawing;
        Finish.IsEnabled=ready && drawing && Canvas.Draft!=null;
        Discard.IsEnabled=!loading && (busy || drawing || Canvas.Draft!=null || drag!=null);
        Undo.IsEnabled=ready && previousFrame!=null && Canvas.Draft==null && !drawing;
        BindButton.IsEnabled=ready && !drawing && Canvas.Selected<0 && Canvas.Draft!=null;
        Guard.IsEnabled=BindButton.IsEnabled && State!.CanProtect;
        Directions.IsEnabled=ready && Canvas.Selected>=0 && Editable && Canvas.Draft==null;
        List.IsEnabled=ready && !drawing && Canvas.Draft==null;
        Canvas.Cursor=drawing?Cursors.Cross:Cursors.Arrow;
        Zoom.Text=State==null?"":$"{Canvas.View.Scale*VisualTreeHelper.GetDpi(Canvas).DpiScaleX:P0}";
        if (message!=null)
        {
            Status.Text=message;
            Status.Foreground=error?Brushes.LightSalmon:Brushes.Gainsboro;
        }
        Canvas.InvalidateVisual();
    }

    private async void Open(object sender,RoutedEventArgs e)
    {
        if (loading || busy || drag!=null || pan!=null) return;
        var picker=new OpenFileDialog { Filter="RGB8 photographs|*.jpg;*.jpeg;*.png;*.bmp" };
        if (picker.ShowDialog(this)!=true) return;
        if (State!=null && (State.Features.Length>0 || Canvas.First!=null) &&
            MessageBox.Show(this,"Discard the current preview and traces?","Open photo",MessageBoxButton.OKCancel)!=MessageBoxResult.OK) return;
        loading=true;
        Refresh("Opening preview…");
        try
        {
            var frame=await Task.Run(()=>
            {
                var photo=PhotoFile.Load(picker.FileName);
                return new Frame(new Session(photo),PhotoFile.Bitmap(photo,photo.Original));
            });
            SetPhoto(frame.State,frame.Image,picker.SafeFileName);
        }
        catch (Exception ex) { Refresh(ex.Message,true); }
        finally { loading=false; Refresh(); }
    }

    internal void SetPhoto(Session session,BitmapSource original,string name)
    {
        queue.Cancel();
        previousFrame=transaction=null;
        Canvas.Selected=-1;
        Canvas.First=null;
        Canvas.Draft=null;
        Canvas.Hidden=Canvas.Invalid=false;
        List.Items.Clear();
        Canvas.State=session;
        Canvas.Original=Canvas.Preview=original;
        var p=session.Photo;
        Metadata.Text=$"{name}   {p.Width} × {p.Height}   ·   RGB8 preview {p.RasterWidth} × {p.RasterHeight}";
        Fit(this,new RoutedEventArgs());
        StartDrawing();
    }

    private void ShowFrame(Frame frame)
    {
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
    }

    private void Actual(object sender,RoutedEventArgs e) =>
        ZoomTo(Center,1/VisualTreeHelper.GetDpi(Canvas).DpiScaleX);

    private void ZoomTo(P pivot,double scale)
    {
        if (State==null || drag!=null) return;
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
        if (drag!=null) return;
        Canvas.Hidden=!Canvas.Hidden;
        Refresh(Canvas.Hidden?"Overlays hidden. Press Ctrl+H to resume editing.":"Overlays visible.");
    }

    private void Compare(object sender,MouseButtonEventArgs e)
    {
        Canvas.Compare=e.ButtonState==MouseButtonState.Pressed;
        Refresh();
    }

    private void EndCompare(object sender,MouseEventArgs e)
    {
        Canvas.Compare=false;
        Refresh();
    }

    private void DeactivateEditor(object sender,EventArgs e)
    {
        Canvas.Compare=false;
        if (drag!=null) Cancel(sender,new RoutedEventArgs());
        Refresh();
    }

    private void Start(object sender,RoutedEventArgs e) => StartDrawing();

    private void StartDrawing()
    {
        List.SelectedIndex=-1;
        Canvas.Selected=-1;
        Canvas.Hidden=false;
        drawing=true;
        Canvas.Focus();
        Refresh("Click successive anchors, then press Enter to refine the curve.");
    }

    private void Complete(object sender,RoutedEventArgs e)
    {
        drawing=false;
        Refresh("Refine the trace, then bind it or protect it.");
    }

    private void SelectFeature(object sender,System.Windows.Controls.SelectionChangedEventArgs e)
    {
        Canvas.Selected=List.SelectedIndex;
        Refresh(Canvas.Selected<0?"":Editable?"Drag controls or straighten the target.":"Protected in original coordinates.");
    }

    private void Cancel(object sender,RoutedEventArgs e)
    {
        queue.Cancel();
        busy=false;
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
            Canvas.Draft=null;
            Canvas.First=null;
            drawing=false;
        }
        pan=null;
        Canvas.Invalid=false;
        Canvas.ReleaseMouseCapture();
        Refresh("Cancelled.");
    }

    private void Revert(object sender,RoutedEventArgs e)
    {
        var frame=previousFrame!;
        previousFrame=null;
        List.SelectedIndex=-1;
        if (frame.State.Features.Length<List.Items.Count)
        {
            Canvas.Draft=State!.Features[^1].Path;
            Canvas.First=Canvas.Draft.Parts[0].A;
            List.Items.RemoveAt(List.Items.Count-1);
        }
        ShowFrame(frame);
        if (Canvas.Draft==null && List.Items.Count>0) List.SelectedIndex=List.Items.Count-1;
        Refresh("Last change undone.");
    }

    private void Bind(object sender,RoutedEventArgs e) => CaptureTrace(false);
    private void Protect(object sender,RoutedEventArgs e) => CaptureTrace(true);

    private void CaptureTrace(bool protect)
    {
        var path=Canvas.Draft!;
        var state=State!;
        var image=Canvas.Preview!;
        busy=true;
        Refresh("Checking trace…");
        queue.Submit(t=>new(state.Bind(path,protect,t),image),frame=>
        {
            previousFrame=new(state,image);
            ShowFrame(frame);
            busy=false;
            Canvas.Draft=null;
            Canvas.First=null;
            Canvas.Invalid=false;
            List.Items.Add($"{List.Items.Count+1}    "+(protect?"Protected":"Bound"));
            List.SelectedIndex=List.Items.Count-1;
            Refresh(protect?"Protected. Draw another feature.":"Bound without changing pixels. Drag controls or straighten.");
        },ex=>{ busy=false; Canvas.Invalid=true; Refresh(ex.Message,true); });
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
        bool Superseded()
        {
            busy=false;
            if (drag==null || ReferenceEquals(path,Canvas.Draft)) return false;
            Request(Canvas.Draft!);
            return true;
        }
        busy=true;
        var timer=Stopwatch.StartNew();
        Refresh("Updating preview…");
        queue.Submit(token=>
        {
            var next=state.Edit(id,path,token);
            return new(next,PhotoFile.Bitmap(next.Photo,next.Pixels));
        },frame=>
        {
            if (Superseded()) return;
            ShowFrame(frame);
            if (drag==null)
            {
                previousFrame=transaction;
                transaction=null;
                Canvas.Draft=null;
            }
            Refresh($"Curve {id+1}   ·   {timer.Elapsed.TotalMilliseconds:F0} ms   ·   maximum error bound {State!.ErrorBound:F4} px");
        },ex=>
        {
            if (Superseded()) return;
            if (drag==null)
            {
                if (transaction?.State!=State) previousFrame=transaction;
                transaction=null;
            }
            Canvas.Invalid=true;
            string reason=ex.Message switch
            {
                var m when m.StartsWith("Incompatible")=>"Check other targets, protected features and fixed borders for conflicts.",
                var m when m.StartsWith("Unresolved curve")=>"The mesh cannot resolve this shape within 0.05 px. Try a smaller move.",
                var m when m.StartsWith("Foldover")=>"The edit folds or collapses the image. Reduce the move.",
                _=>ex.Message
            };
            Refresh($"Curve {id+1} rejected. {reason} Last valid preview retained. Esc to clear.",true);
        });
    }

    private void Down(object sender,MouseButtonEventArgs e)
    {
        if (State==null || loading || Canvas.Compare || drag!=null || pan!=null) return;
        Canvas.Focus();
        P q=Pointer(e),p=Canvas.View.Image(q);
        if (e.ChangedButton==MouseButton.Middle || Keyboard.IsKeyDown(Key.Space))
        {
            pan=q;
            Canvas.CaptureMouse();
            Refresh();
            return;
        }
        if (busy || Canvas.Hidden || e.ChangedButton!=MouseButton.Left) return;
        if (drawing)
        {
            AddAnchor(p);
            return;
        }
        if (!Editable || Active is not Trace trace) return;
        foreach (var (id,pos) in trace.Controls().OrderBy(c=>(c.Position-p).Length))
        {
            if ((pos-p).Length*Canvas.View.Scale>9) break;
            drag=new(trace,id,p,new(State,Canvas.Preview!));
            Canvas.CaptureMouse();
            Refresh();
            break;
        }
    }

    internal void AddAnchor(P p)
    {
        if (!drawing || State==null || p.X<0 || p.Y<0 || p.X>State.Photo.Width || p.Y>State.Photo.Height) return;
        if (Canvas.First is P start)
        {
            var parts=Canvas.Draft?.Parts ?? [];
            var last=parts.Length==0?start:parts[^1].D;
            if ((p-last).Length<1e-6) return;
            Canvas.Draft=new(parts.Add(Cubic.Line(last,p)));
        }
        else Canvas.First=p;
        Refresh();
    }

    private void Move(object sender,MouseEventArgs e)
    {
        var q=Pointer(e);
        if (pan is P previous)
        {
            fit=false;
            Canvas.View=Canvas.View.Pan(q-previous);
            pan=q;
            Refresh();
        }
        else if (drag!=null)
        {
            var delta=Canvas.View.Image(q)-drag.Down;
            var trace=Keyboard.Modifiers.HasFlag(ModifierKeys.Control)
                ? drag.Start.Transform(p=>p+delta)
                : drag.Start.Move(drag.Id,delta,Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            Canvas.Invalid=false;
            if (Canvas.Selected>=0) Request(trace);
            else { Canvas.Draft=trace; Refresh(); }
        }
    }

    private void Up(object sender,MouseButtonEventArgs e)
    {
        if (!Canvas.IsMouseCaptured) return;
        bool final=drag!=null && Canvas.Selected>=0 && Canvas.Draft!=null;
        pan=null;
        drag=null;
        Canvas.ReleaseMouseCapture();
        if (final) Request(Canvas.Draft!);
        else Refresh();
    }

    private void LostPointer(object sender,MouseEventArgs e)
    {
        pan=null;
        if (drag!=null) Cancel(sender,new RoutedEventArgs());
        Refresh();
    }

    private void KeyPressed(object sender,KeyEventArgs e)
    {
        if (loading) return;
        bool ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (ctrl && e.Key==Key.O) Open(sender,e);
        else if (ctrl && e.Key==Key.H) Toggle(sender,e);
        else if (ctrl && e.Key==Key.Z && Undo.IsEnabled) Revert(sender,e);
        else if (e.Key==Key.O && drag==null) { Canvas.Compare=true; Refresh(); }
        else if (e.Key==Key.F && drag==null) Fit(sender,e);
        else if (e.Key==Key.Escape && Discard.IsEnabled) Cancel(sender,e);
        else if (e.Key==Key.Enter && Finish.IsEnabled) Complete(sender,e);
        else if (e.Key==Key.P && Draw.IsEnabled) StartDrawing();
        else return;
        e.Handled=true;
    }

    private void KeyReleased(object sender,KeyEventArgs e)
    {
        if (e.Key==Key.O) { Canvas.Compare=false; Refresh(); }
    }
}
