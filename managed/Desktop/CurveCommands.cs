using System.Windows;
using System.Windows.Controls;
using CurveWarp.Editing;
using Trace=CurveWarp.Editing.Trace;
using P=CurveWarp.Geometry.Point;

namespace CurveWarp.Desktop;

public partial class Editor
{
    private ListBoxItem? rowUnderPointer,highlightedRow;

    private void EnterCurveRow(object sender,System.Windows.Input.MouseEventArgs e)
    {
        rowUnderPointer=(ListBoxItem)sender;
        HighlightCurve(-1);
    }

    private void LeaveCurveRow(object sender,System.Windows.Input.MouseEventArgs e)
    {
        if (rowUnderPointer!=sender) return;
        rowUnderPointer=null;
        UpdateCursor();
    }

    private void HighlightCurve(int canvasHit)
    {
        int index=canvasHit;
        if (index<0 && rowUnderPointer!=null) index=List.Items.IndexOf(rowUnderPointer);
        if (index<0 || State==null || !List.IsEnabled || !Idle || Canvas.Hidden ||
            index>=List.Items.Count || index>=State.Features.Length || !State.Features[index].Visible)
            index=-1;
        var row=index<0 ? null : (ListBoxItem)List.Items[index];
        if (highlightedRow==row && Canvas.Hovered==index) return;
        if (highlightedRow!=null) highlightedRow.Tag=null;
        highlightedRow=row;
        Canvas.Hovered=index;
        if (row!=null)
        {
            row.Tag="Hover";
            if (canvasHit>=0 && List.IsVisible) List.ScrollIntoView(row);
        }
        Canvas.InvalidateVisual();
    }

    private void AddCurveRow(Feature feature)
    {
        var row=new ListBoxItem();
        SetCurveRow(row,List.Items.Count,feature);
        List.Items.Add(row);
    }

    private static string Role(Feature f) => f.Unbound ? "Unbound" : f.Protected ? "Protected" : "Bound";

    private static void SetCurveRow(ListBoxItem row,int index,Feature feature)
    {
        row.Content=$"{index+1}    "+(feature.Name ?? Role(feature)) +
            (feature.Unbound && feature.Name!=null ? " · Unbound" : "");
        row.ToolTip=feature.Radius is double radius ? $"{row.Content} · {radius} px" : row.Content;
        row.DataContext=feature;
    }

    private TextBox? nameEditor;

    private void NamePressed(object sender,System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount!=2 || sender is not TextBlock { TemplatedParent:ListBoxItem row }) return;
        e.Handled=true;
        BeginRename(row);
    }

    internal void BeginRename(ListBoxItem row)
    {
        int index=List.Items.IndexOf(row);
        if (!List.IsEnabled || State==null || index<0) return;
        List.SelectedIndex=index;
        var feature=State.Features[index];
        var box=(TextBox)row.Template.FindName("CurveName",row);
        box.MaxLength=Feature.MaxNameLength;
        box.Text=feature.Name ?? Role(feature);
        nameEditor=box;
        box.Visibility=Visibility.Visible;
        box.Focus();
        box.SelectAll();
        Refresh("Enter saves the name. Esc cancels. Clear the name to restore the default label.");
    }

    private void NameLostFocus(object sender,System.Windows.Input.KeyboardFocusChangedEventArgs e)
    {
        if (sender==nameEditor) FinishRename();
    }

    private void FinishRename(bool commit=true)
    {
        if (nameEditor is not { } box) return;
        nameEditor=null;
        box.Visibility=Visibility.Collapsed;
        Refresh(commit ? "" : "Rename cancelled.");
        if (!commit || State==null || box.TemplatedParent is not ListBoxItem row) return;
        int index=List.Items.IndexOf(row);
        if (index<0) return;
        var before=State;
        var feature=before.Features[index];
        string text=box.Text.Trim();
        if (feature.Name==null && text==Role(feature)) return;
        if (text.Any(char.IsControl) || text.Length>Feature.MaxNameLength)
        {
            Refresh("Use a single line of up to 100 characters for the curve name.",true);
            return;
        }
        var next=before.Rename(index,text.Length==0 ? null : text);
        if (next==before) return;
        // A name change leaves the pre-bind frame valid for extending the latest line.
        if (CanResumeBinding && index==Canvas.Selected)
            adjacent=adjacent! with { AutoBound=next.Features[index] };
        else adjacent=new(before,Canvas.Preview!);
        history.Record(Snapshot(before,Canvas.Selected),Snapshot(next,Canvas.Selected));
        ShowFrame(new(next,Canvas.Preview!));
        SetCurveRow(row,index,next.Features[index]);
        Refresh("Curve renamed.");
    }

    private void DisplayFeatures(Frame frame,int selected)
    {
        List.SelectedIndex=-1;
        List.Items.Clear();
        ShowFrame(frame);
        foreach (var feature in frame.State.Features) AddCurveRow(feature);
        List.SelectedIndex=selected;
    }

    private void ToggleSources(object sender,RoutedEventArgs e)
    {
        Canvas.ShowSources=!Canvas.ShowSources;
        Refresh(Canvas.ShowSources?"Dashed lines show original positions.":"Source curves hidden.");
    }

    private void ShowOrHide(object sender,RoutedEventArgs e)
    {
        if (!List.IsEnabled || State==null || sender is not Button { TemplatedParent:ListBoxItem row }) return;
        int index=List.Items.IndexOf(row);
        if (index<0) return;
        // Visibility shares the map and raster. Keep the row, selection and scroll position intact.
        var before=State;
        var next=before.ToggleVisibility(index);
        adjacent=new(before,Canvas.Preview!);
        history.Record(Snapshot(before,Canvas.Selected),Snapshot(next,Canvas.Selected));
        ShowFrame(new(next,Canvas.Preview!));
        row.DataContext=next.Features[index];
        Refresh(next.Features[index].Visible ? "Curve shown." : "Curve hidden. The correction is unchanged.");
    }

    private void ToggleProtection(object sender,RoutedEventArgs e)
    {
        if (!List.IsEnabled || State==null || sender is not Button { TemplatedParent:ListBoxItem row }) return;
        int index=List.Items.IndexOf(row);
        if (index<0) return;
        var feature=State.Features[index];
        if (feature.Protected) UnbindCurve(index);
        else if (feature.Unbound)
            Manage((s,_,t)=>s.Rebind(index,t),"Bound to the current photo.",updateRow:index);
        else
            Manage((s,_,t)=>s.Protect(index,t),"Protected at its current position.",updateRow:index);
    }

    private void ResetCurve() =>
        Manage((s,i,t)=>s.Reset(i,t),"Reset to source. The curve remains bound.");

    internal Func<string,bool>? ConfirmDeletion { get; set; }

    private void DeleteCurve(object sender,RoutedEventArgs e)
    {
        if (sender is Button { TemplatedParent:ListBoxItem row })
            RequestDelete(List.Items.IndexOf(row));
    }

    private void RequestDelete(int index)
    {
        if (!List.IsEnabled || State==null || index<0 || index>=State.Features.Length) return;
        var feature=State.Features[index];
        string role=Role(feature).ToLowerInvariant();
        string description=feature.Visible ? role : $"hidden, {role}";
        string label=feature.Name==null ? "" : $" “{feature.Name}”";
        string question=$"Delete curve {index+1}{label} ({description})?";
        if (!feature.Unbound) question+="\n\nThis removes its contribution to the correction.";
        bool confirmed=ConfirmDeletion?.Invoke(question) ??
            MessageBox.Show(this,question,"Delete curve",MessageBoxButton.YesNo,
                MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        if (confirmed && List.IsEnabled && State?.Features.ElementAtOrDefault(index)==feature)
            Manage((s,_,t)=>s.Delete(index,t),"Curve removed.",removedRow:index);
    }

    private void UnbindCurve(int index) =>
        Manage((s,_,t)=>s.Unbind(index,t),"Unbound. Refine the trace without warping the photo.",updateRow:index);

    // Structural operations publish their selection, geometry and raster together.
    private void Manage(Func<Session,int,CancellationToken,Session> change,string message,
        int? updateRow=null,int? removedRow=null)
    {
        if (RadiusPending) { Refresh(RadiusHint); return; }
        var before=new Frame(State!,Canvas.Preview!);
        int id=Canvas.Selected;
        var original=Canvas.Original!;
        transaction=before;
        busy=true;
        Refresh("Updating curves…");
        queue.Submit(token=>
        {
            var next=CheckSession(change(before.State,id,token));
            var image=next.Map==before.State.Map ? before.Image :
                next.Map.Identity ? original : PreviewBitmap(next,token);
            return new(next,image);
        },frame=>
        {
            busy=false;
            transaction=null;
            if (frame.State==before.State) { Refresh("No change."); return; }
            adjacent=before;
            int selected=Math.Min(id,frame.State.Features.Length-1);
            if (removedRow<id) selected=id-1;
            history.Record(Snapshot(before.State,id),Snapshot(frame.State,selected));
            if (updateRow is int index)
            {
                ShowFrame(frame);
                SetCurveRow((ListBoxItem)List.Items[index],index,frame.State.Features[index]);
            }
            else DisplayFeatures(frame,selected);
            Refresh(message);
        },ex=>
        {
            busy=false;
            transaction=null;
            string reason=Guidance.Edit(ex);
            Refresh($"Change rejected. {reason} Previous correction retained.",true);
        });
    }

    internal void InsertAnchor(int part,double t)
    {
        if (Canvas.Selected>=0)
            Manage((s,i,_)=>s.Insert(i,part,t),"Anchor inserted. The photo is unchanged.");
        else ChangeTrace(p=>p.Insert(part,t));
    }

    internal void ChangeTrace(Func<Trace,Trace> change)
    {
        if (Canvas.Selected>=0)
        {
            Manage((s,i,t)=>s.Edit(i,change(s.Features[i].Path),t),"Curve updated.");
            return;
        }
        try
        {
            var before=Unbound();
            var candidate=change(Canvas.Draft!);
            if (!AcceptDraft(candidate)) return;
            Canvas.Draft=candidate;
            Canvas.First=Canvas.Draft.Parts[0].A;
            history.Record(before,Unbound());
            StartPreparation(State!,Canvas.Draft);
            Refresh("Trace updated.");
        }
        catch (ArgumentException ex) { Refresh(ex.Message,true); }
    }

    // Only the unchanged, freshly captured line has an exact pre-bind frame.
    private bool CanResumeBinding => Canvas.Selected>=0 && Canvas.Selected==State!.Features.Length-1 &&
        ReferenceEquals(adjacent?.AutoBound,State.Features[Canvas.Selected]);

    private void ContinueDrawing(bool atStart)
    {
        StopPreparation();
        if (Canvas.Selected>=0)
        {
            var feature=State!.Features[Canvas.Selected];
            if (!feature.Unbound && !CanResumeBinding) return;
            pausedIndex=Canvas.Selected;
            pausedBinding=new(State,Canvas.Preview!);
            Canvas.Draft=feature.Path;
            draftName=feature.Name;
            Canvas.First=feature.Path.Parts[0].A;
            drawingProtection=feature.Protected || feature.WasProtected;
            DisplayFeatures(feature.Unbound ? new Frame(State.Delete(pausedIndex),Canvas.Preview!) : adjacent!,-1);
        }
        continuation=Unbound();
        extendStart=atStart;
        anchors.Clear();
        drawing=true;
        Canvas.Focus();
        Refresh("Extend the curve. Enter finishes, Select keeps it unbound and Esc cancels the extension.");
    }

    private int AnchorAt(Trace trace,P screen)
    {
        var p=Canvas.View.Image(screen);
        var anchor=trace.Controls().Where(c=>c.Id.Slot is 0 or 3).MinBy(c=>(c.Position-p).Length);
        if ((anchor.Position-p).Length*Canvas.View.Scale>9) return -1;
        return anchor.Id.Slot==0 ? 0 : anchor.Id.Segment+1;
    }

    private (Trace Path,int Curve,int Anchor)? MenuHit(P screen)
    {
        if (State==null || RadiusPending || !Idle || drawing || Canvas.Hidden || Canvas.Invalid || Canvas.References!=null)
            return null;
        // Give the active curve priority, then check visible strokes from front to back.
        if (Active is Trace current && Editable)
        {
            int anchor=AnchorAt(current,screen);
            if (anchor>=0 || Canvas.HitsStroke(current,screen)) return (current,Canvas.Selected,anchor);
        }
        if (!List.IsEnabled || Canvas.Draft!=null) return null;
        int hit=StrokeAt(screen);
        if (hit<0) return null;
        var path=State.Features[hit].Path;
        return (path,hit,AnchorAt(path,screen));
    }

    private bool CanRemoveAnchor(Trace trace,int curve,int index) =>
        trace.Parts.Length>1 && (curve<0 || State!.Features[curve] is { Protected:false } feature &&
            (feature.Unbound || index>0 && index<trace.Parts.Length));

    private bool DeleteAtPointer()
    {
        if (canvasPointer is P screen && MenuHit(screen) is { Anchor:>=0 } hit)
        {
            // A non-removable anchor must never fall through to whole-curve deletion.
            if (CanRemoveAnchor(hit.Path,hit.Curve,hit.Anchor))
            {
                if (hit.Curve!=Canvas.Selected) List.SelectedIndex=hit.Curve;
                ChangeTrace(path=>path.Remove(hit.Anchor));
            }
            return true;
        }
        if (!List.IsEnabled || Canvas.Selected<0) return false;
        RequestDelete(Canvas.Selected);
        return true;
    }

    internal ContextMenu? AnchorMenu(P screen)
    {
        if (MenuHit(screen) is not { } hit) return null;
        var (trace,selected,index)=hit;
        if (selected!=Canvas.Selected) List.SelectedIndex=selected;
        var state=State!;
        var menu=new ContextMenu { PlacementTarget=Canvas };
        MenuItem Add(string label,Action action,bool enabled=true,bool check=false)
        {
            var item=new MenuItem { Header=label,IsEnabled=enabled,IsChecked=check };
            item.Click+=(_,_)=>
            {
                if (state==State && selected==Canvas.Selected && Active==trace && !busy && !loading)
                    action();
            };
            menu.Items.Add(item);
            return item;
        }
        bool onAnchor=index>=0;
        bool interior=index>0 && index<trace.Parts.Length;
        bool unbound=selected<0 || state.Features[selected].Unbound;
        if (onAnchor && !interior && (unbound || CanResumeBinding))
            Add("Continue drawing",()=>ContinueDrawing(index==0));
        if (selected>=0 && state.Features[selected].Protected)
        {
            Add("Unbind protected feature",()=>UnbindCurve(selected));
            return menu;
        }
        if (onAnchor)
        {
            if (interior)
            {
                foreach (var mode in Enum.GetValues<Tangent>())
                    Add(mode.ToString(),()=>ChangeTrace(path=>path.ConvertJoin(index,mode)),
                        check:trace.Mode(index)==mode);
                menu.Items.Add(new Separator());
            }
            if (CanRemoveAnchor(trace,selected,index))
                Add("Remove anchor",()=>ChangeTrace(path=>path.Remove(index))).InputGestureText="Delete";
            if (!interior && !unbound && !CanResumeBinding) Refresh("Unbind before extending or trimming an endpoint.");
        }
        else
        {
            var (part,t)=trace.Nearest(Canvas.View.Image(screen));
            Add("Insert anchor",()=>InsertAnchor(part,t),t>0 && t<1);
        }
        if (!unbound)
        {
            Add("Reset to source",ResetCurve);
            Add("Unbind curve",()=>UnbindCurve(selected));
        }
        return menu;
    }
}
