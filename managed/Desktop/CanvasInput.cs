using System.Windows;
using System.Windows.Input;
using CurveWarp.Editing;
using P=CurveWarp.Geometry.Point;

namespace CurveWarp.Desktop;

public partial class Editor
{
    private Key comparisonKey;
    private bool spaceHeld;
    private MouseButton panButton;

    internal bool ViewShortcut(Key key,ModifierKeys modifiers,bool repeat=false)
    {
        if (State==null || loading || drag!=null || pan!=null || referenceDrag>=0) return false;
        var command=Lookup(key,modifiers);
        if (Radius.IsKeyboardFocusWithin && !modifiers.HasFlag(ModifierKeys.Control)) return false;
        if (command==Command.Fit)
        {
            if (!repeat) Fit(this,new RoutedEventArgs());
        }
        else if (command==Command.Actual)
        {
            if (!repeat) Actual(this,new RoutedEventArgs());
        }
        else if (command==Command.Selection && ZoomSelection.IsEnabled)
        {
            if (!repeat) ZoomCurve(this,new RoutedEventArgs());
        }
        else if (command==Command.Draw && Draw.IsEnabled && !Radius.IsKeyboardFocusWithin)
        {
            if (!repeat) StartDrawing();
        }
        else if (command==Command.Original)
        {
            if (!repeat && !Canvas.Compare)
            {
                comparisonKey=key;
                Canvas.Compare=true;
                Refresh();
            }
        }
        else return false;
        return true;
    }

    internal bool ReleaseComparison(Key key)
    {
        if (comparisonKey==Key.None || (key!=comparisonKey &&
            !(comparisonKey==Key.B && key is Key.LeftCtrl or Key.RightCtrl))) return false;
        comparisonKey=Key.None;
        Canvas.Compare=false;
        Refresh();
        return true;
    }

    private Control? ControlAt(Trace trace,P screen)
    {
        Control? control=null;
        double nearest=9;
        foreach (var (id,pos) in trace.Controls())
        {
            double distance=(Canvas.View.Screen(pos)-screen).Length;
            if (distance>nearest) continue;
            control=id;
            nearest=distance;
        }
        return control;
    }

    // The selected controls take priority. Other visible strokes can be
    // selected directly, topmost first. A draft keeps exclusive editing.
    private (int Index,Control? Id)? SelectionHit(P screen)
    {
        if (State==null || !Idle || inspectionOnly || RadiusPending || Canvas.Hidden ||
            drawing || Canvas.References!=null) return null;
        if (Active is Trace trace && Editable)
        {
            var id=ControlAt(trace,screen);
            if (id!=null || Canvas.HitsStroke(trace,screen)) return (Canvas.Selected,id);
        }
        if (Canvas.Draft!=null || !List.IsEnabled) return null;
        int hit=StrokeAt(screen);
        if (hit<0) return null;
        // Pressing a different stroke selects it before the drag starts.
        return (hit,ControlAt(State.Features[hit].Path,screen));
    }

    private int StrokeAt(P screen)
    {
        for (int i=State!.Features.Length-1;i>=0;i--)
            if (State.Features[i].Visible && Canvas.HitsStroke(State.Features[i].Path,screen)) return i;
        return -1;
    }

    internal bool PanGesture(MouseButton button) =>
        button==MouseButton.Right || button==MouseButton.Left && (spaceHeld || inspectionOnly);

    private void UpdateCursor()
    {
        if (Canvas.IsMouseOver)
        {
            var q=Mouse.GetPosition(Canvas);
            UpdatePointer(new P(q.X,q.Y),Keyboard.Modifiers);
        }
        else UpdatePointer(null);
    }

    // Project in original image pixels so zoom and pan cannot change the angle.
    private P? DrawingPoint(P pointer,ModifierKeys modifiers)
    {
        if (!InsidePhoto(pointer)) return null;
        if (!modifiers.HasFlag(ModifierKeys.Shift) || DrawingTip is not P tip) return pointer;
        var delta=pointer-tip;
        double x=Math.Abs(delta.X),y=Math.Abs(delta.Y);
        double threshold=Math.Sqrt(2)-1; // tan(22.5 degrees)
        P point;
        if (y<=x*threshold) point=new(pointer.X,tip.Y);
        else if (x<=y*threshold) point=new(tip.X,pointer.Y);
        else
        {
            // Shorten both components equally if the diagonal reaches an edge.
            var photo=State!.Photo;
            double roomX=delta.X>0 ? photo.Width-tip.X : tip.X;
            double roomY=delta.Y>0 ? photo.Height-tip.Y : tip.Y;
            double step=Math.Min((x+y)/2,Math.Min(roomX,roomY));
            point=tip+new P(Math.CopySign(step,delta.X),Math.CopySign(step,delta.Y));
        }
        return InsidePhoto(point) ? point : null;
    }

    private bool HitsDrawingTip(P screen) => DrawingTip is P tip &&
        Canvas.AnchorBounds(tip).Contains(screen.X,screen.Y);

    private Cursor SelectionCursor((int Index,Control? Id)? selection,ModifierKeys modifiers)
    {
        Control? id;
        if (drag!=null) id=drag.Id;
        else
        {
            if (selection is not { } hit) return Cursors.Arrow;
            if (hit.Index>=0 && State!.Features[hit.Index].Protected) return CanvasCursors.Locked;
            id=hit.Id;
        }
        if (id==null || modifiers.HasFlag(ModifierKeys.Control)) return Cursors.SizeAll;
        return id.Value.Slot is 0 or 3 ? CanvasCursors.MoveAnchor : CanvasCursors.MoveHandle;
    }

    internal void UpdatePointer(P? screen,ModifierKeys modifiers=0)
    {
        (P,P)? guide=null;
        bool finish=false;
        if (drawing && Idle && !spaceHeld && !Canvas.Hidden && DrawingTip is P tip && screen is P q)
        {
            if (HitsDrawingTip(q)) finish=CanFinish;
            else if (DrawingPoint(Canvas.View.Image(q),modifiers) is P end) guide=(tip,end);
        }
        var hit=!spaceHeld && screen is P pointer ? SelectionHit(pointer) : null;
        HighlightCurve(hit?.Index ?? -1);
        Canvas.Cursor=pan!=null || spaceHeld && State!=null && !loading && !Canvas.Compare &&
            drag==null && referenceDrag<0 ? CanvasCursors.OpenHand :
            finish ? CanvasCursors.Finish :
            drawing && !Canvas.Hidden && !Canvas.Compare ? Cursors.Cross : SelectionCursor(hit,modifiers);
        if (Canvas.Guide==guide) return;
        Canvas.Guide=guide;
        Canvas.InvalidateVisual();
    }

    internal void BeginPan(P screen,MouseButton button)
    {
        pan=screen;
        panButton=button;
        Refresh();
    }

    internal void MovePan(P screen)
    {
        if (pan is not P previous) return;
        var delta=screen-previous;
        pan=screen;
        if (delta!=default) PanBy(delta);
    }

    internal void FinishPan(P screen,MouseButton button)
    {
        if (pan==null || panButton!=button) return;
        MovePan(screen);
        EndDrag();
    }
}
