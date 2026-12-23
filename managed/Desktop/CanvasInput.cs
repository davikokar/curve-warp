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
        bool ctrl=modifiers==ModifierKeys.Control;
        if (!ctrl && modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return false;
        // O and F cannot be part of a numeric radius. View commands also work
        // while the radius box has focus, without committing its pending value.
        if (key==Key.F)
        {
            if (!repeat) Fit(this,new RoutedEventArgs());
        }
        else if (ctrl && key is Key.D1 or Key.NumPad1)
        {
            if (!repeat) Actual(this,new RoutedEventArgs());
        }
        else if (key==Key.P && Draw.IsEnabled && !Radius.IsKeyboardFocusWithin)
        {
            if (!repeat) StartDrawing();
        }
        else if (key==(ctrl ? Key.B : Key.O))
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

    private bool HitTrace(Trace trace,P screen,out Control? control)
    {
        control=null;
        double nearest=9;
        foreach (var (id,pos) in trace.Controls())
        {
            double distance=(Canvas.View.Screen(pos)-screen).Length;
            if (distance>nearest) continue;
            control=id;
            nearest=distance;
        }
        return control!=null || Canvas.HitsStroke(trace,screen);
    }

    // The selected controls take priority. Other visible strokes can be
    // selected directly, topmost first. A draft keeps exclusive editing.
    internal int CurveAt(P screen)
    {
        if (State==null || Canvas.Hidden || drawing || Canvas.References!=null) return -1;
        if (Active is Trace trace && Editable && HitTrace(trace,screen,out _))
            return Canvas.Selected;
        if (Canvas.Draft!=null || !List.IsEnabled) return -1;
        return StrokeAt(screen);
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
        Canvas.Cursor=pan!=null || spaceHeld && State!=null && !loading && !Canvas.Compare &&
            drag==null && referenceDrag<0 ? PanCursor.OpenHand :
            drawing && !Canvas.Hidden && !Canvas.Compare ? Cursors.Cross : Cursors.Arrow;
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
