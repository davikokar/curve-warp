using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CurveWarp.Editing;
using P=CurveWarp.Geometry.Point;

namespace CurveWarp.Desktop;

public partial class Editor
{
    private enum Command
    {
        None, Help, Fit, Actual, Selection, Draw, Original, Baseline, Overlays,
        Pan, Finish, Escape, RemoveLastAnchor, Delete, Undo, Redo, Open, Restore, Save
    }

    private sealed record Shortcut(Command Action,string Description,Key Key,ModifierKeys Modifiers=0,
        Key Alternate=Key.None,bool DesktopOnly=false)
    {
        public bool Matches(Key key,ModifierKeys modifiers) =>
            (key==Key && modifiers==Modifiers) ||
            (Alternate!=Key.None && key==Alternate && modifiers is ModifierKeys.None or ModifierKeys.Shift);

        public string Label
        {
            get
            {
                var name=Key switch { Key.D1=>"1", Key.D2=>"2", Key.Enter=>"Enter", Key.Escape=>"Esc",
                    Key.Back=>"Backspace", _=>Key.ToString() };
                string prefix=Modifiers switch { ModifierKeys.Control=>"Ctrl+", ModifierKeys.None=>"", _=>"Ctrl+Shift+" };
                return Alternate==Key.None ? prefix+name : $"{Alternate} / {prefix}{name}";
            }
        }
        public string Hint => $"{Description} ({Label})";
    }

    private const ModifierKeys Ctrl=ModifierKeys.Control;
    private static readonly Shortcut[] shortcuts=[
        new(Command.Help,"Show or hide keyboard shortcuts",Key.F1),
        new(Command.Fit,"Fit the photo to the window",Key.F,Ctrl,Key.F),
        new(Command.Actual,"Inspect at 100% (one image pixel per screen pixel)",Key.D1,Ctrl),
        new(Command.Selection,"Zoom to curve · Frame the selected curve or draft",Key.D2,Ctrl),
        new(Command.Pan,"Hold and drag to pan, even while drawing",Key.Space),
        new(Command.Original,"Hold to see the original without overlays",Key.B,Ctrl,Key.O),
        new(Command.Baseline,"Hold for bicubic after choosing another method at 100% or above",Key.I,Ctrl),
        new(Command.Overlays,"Show or hide overlays",Key.H,Ctrl),
        new(Command.Draw,"Draw line · Bind the line when you finish",Key.P,Ctrl,Key.P),
        new(Command.RemoveLastAnchor,"Remove the last point and keep drawing",Key.Back),
        new(Command.Finish,"Finish the trace or confirm a radius or reference line",Key.Enter),
        new(Command.Escape,"Revert input or cancel the current operation",Key.Escape),
        new(Command.Delete,"Confirm deletion of the selected curve and its contribution",Key.Delete),
        new(Command.Undo,"Undo the last anchor or edit",Key.Z,Ctrl),
        new(Command.Redo,"Redo the last anchor or edit",Key.Y,Ctrl),
        new(Command.Open,"Open a photo",Key.O,Ctrl,DesktopOnly:true),
        new(Command.Restore,"Open an editable session",Key.O,Ctrl|ModifierKeys.Shift,DesktopOnly:true),
        new(Command.Save,"Save an editable session",Key.S,Ctrl,DesktopOnly:true)
    ];
    private static Shortcut BindingFor(Command action) => shortcuts.First(s=>s.Action==action);
    private Command Lookup(Key key,ModifierKeys modifiers)
    {
        key=key switch { Key.NumPad1=>Key.D1, Key.NumPad2=>Key.D2, _=>key };
        foreach (var shortcut in shortcuts)
            if ((!shortcut.DesktopOnly || capture==null) && shortcut.Matches(key,modifiers))
                return shortcut.Action;
        return Command.None;
    }

    private void InitializeShortcuts()
    {
        foreach (var (button,command) in new (Button,Command)[]{
            (HelpButton,Command.Help),(FitButton,Command.Fit),(ActualButton,Command.Actual),
            (ZoomSelection,Command.Selection),(Draw,Command.Draw),(OriginalButton,Command.Original),
            (Baseline,Command.Baseline),(Overlays,Command.Overlays),
            (CancelOperation,Command.Escape),(OpenPhoto,Command.Open),
            (OpenSession,Command.Restore),(SaveSession,Command.Save)})
            button.ToolTip=BindingFor(command).Hint;
    }

    private void ToggleShortcuts(object sender,RoutedEventArgs e)
    {
        if (HelpPanel.Visibility==Visibility.Visible)
        {
            HelpPanel.Visibility=Visibility.Collapsed;
            Workspace.IsEnabled=true;
            if (resumeRadius) Radius.Focus(); else Canvas.Focus();
            return;
        }
        if (leaveChoice!=null || loading || busy || drag!=null || pan!=null || referenceDrag>=0) return;
        resumeRadius=Radius.IsKeyboardFocusWithin;
        ReleaseViewKeys();
        HelpRows.ItemsSource=shortcuts.Where(s=>capture==null || !s.DesktopOnly).ToArray();
        Workspace.IsEnabled=false;
        HelpPanel.Visibility=Visibility.Visible;
        CloseHelp.Focus();
    }
    private bool resumeRadius;

    private void ZoomCurve(object sender,RoutedEventArgs e)
    {
        if (!ZoomSelection.IsEnabled || Active is not { } trace) return;
        // A cubic stays inside its control hull. Include handles and leave 24 DIPs per edge.
        var bounds=Rect.Empty;
        foreach (var (_,point) in trace.Controls()) bounds.Union(new System.Windows.Point(point.X,point.Y));
        if (bounds.IsEmpty) return;
        double scale=Math.Clamp(Math.Min((Canvas.ActualWidth-48)/Math.Max(1,bounds.Width),
            (Canvas.ActualHeight-48)/Math.Max(1,bounds.Height)),1e-5,80);
        fit=false;
        Canvas.View=new Viewport(scale,Center-new P(bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2)*scale);
        Refresh();
    }

    private void ReleaseViewKeys()
    {
        spaceHeld=false;
        comparisonKey=Key.None;
        Canvas.Compare=false;
        Canvas.ShowBaseline=false;
        Refresh();
    }

    private void UpdateHistoryButtons()
    {
        bool available=State!=null && !loading && drag==null && pan==null && !Canvas.Compare &&
            Canvas.References==null && !RadiusPending;
        Undo.IsEnabled=available && (Navigation.CanUndo || busy && !restoring);
        Redo.IsEnabled=available && Navigation.CanRedo;
        string step=Navigation==anchors ? "anchor" : "edit";
        Undo.ToolTip=RadiusPending ? RadiusHint : busy && !restoring ? "Cancel the pending edit ("+BindingFor(Command.Undo).Label+")"
            : $"Undo {step} ({BindingFor(Command.Undo).Label})";
        Redo.ToolTip=RadiusPending ? RadiusHint : $"Redo {step} ({BindingFor(Command.Redo).Label})";
    }
}
