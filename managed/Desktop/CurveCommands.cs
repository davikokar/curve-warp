using System.Windows;
using System.Windows.Controls;
using CurveWarp.Editing;
using Trace=CurveWarp.Editing.Trace;
using P=CurveWarp.Geometry.Point;

namespace CurveWarp.Desktop;

public partial class Editor
{
    private void DisplayFeatures(Frame frame,int selected)
    {
        List.SelectedIndex=-1;
        List.Items.Clear();
        ShowFrame(frame);
        foreach (var feature in frame.State.Features)
            List.Items.Add($"{List.Items.Count+1}    "+(feature.Protected?"Protected":"Bound")+
                (feature.Radius is double radius?$"   · {radius:G5} px":"")+(feature.Visible?"":"   · Hidden"));
        List.SelectedIndex=selected;
    }

    private void ToggleSources(object sender,RoutedEventArgs e)
    {
        Canvas.ShowSources=!Canvas.ShowSources;
        Refresh(Canvas.ShowSources?"Dashed lines show original positions.":"Source curves hidden.");
    }

    private void ShowOrHide(object sender,RoutedEventArgs e) =>
        Manage((s,i,_)=>s.ToggleVisibility(i),"Visibility changed. The correction is unchanged.");

    private void ResetCurve(object sender,RoutedEventArgs e) =>
        Manage((s,i,t)=>s.Reset(i,t),"Reset to source. The curve remains bound.");

    private void DeleteCurve(object sender,RoutedEventArgs e) =>
        Manage((s,i,t)=>s.Delete(i,t),"Curve removed.");

    private void UnbindCurve(object sender,RoutedEventArgs e) =>
        Manage((s,i,t)=>s.Delete(i,t),"Unbound. Refine the trace, bind it again or press Esc.",true);

    // Structural operations publish their selection, geometry and raster together.
    private void Manage(Func<Session,int,CancellationToken,Session> change,string message,bool unbind=false)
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
            var next=CheckSession(change(before.State,id,token),unbind ? before.State.Features[id].Path : null);
            var image=next.Map==before.State.Map ? before.Image :
                next.Map.Identity ? original : PreviewBitmap(next,token);
            return new(next,image);
        },frame=>
        {
            busy=false;
            transaction=null;
            if (frame.State==before.State) { Refresh("No change."); return; }
            adjacent=before;
            int selected=unbind ? -1 : Math.Min(id,frame.State.Features.Length-1);
            Canvas.Draft=unbind ? before.State.Features[id].Path : null;
            Canvas.First=Canvas.Draft?.Parts[0].A;
            if (unbind) Canvas.Hidden=false;
            history.Record(Snapshot(before.State,id),
                Snapshot(frame.State,selected) with { Draft=Canvas.Draft,First=Canvas.First });
            DisplayFeatures(frame,selected);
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

    internal ContextMenu? AnchorMenu(P screen)
    {
        if (State==null || RadiusPending || busy || drawing || Canvas.Hidden || Canvas.Invalid || Canvas.References!=null)
            return null;
        // Decide on press, before mouse capture. Only the active trace displays anchors.
        bool HitsAnchor(Trace path) => path.Controls().Any(c=>c.Id.Slot is 0 or 3 &&
            (Canvas.View.Screen(c.Position)-screen).Length<=9);
        if (Active is not Trace current || !Editable || !(HitsAnchor(current) || Canvas.HitsStroke(current,screen)))
        {
            if (!List.IsEnabled || Canvas.Draft!=null) return null;
            int hit=StrokeAt(screen);
            if (hit<0) return null;
            List.SelectedIndex=hit;
        }
        if (Active is not Trace trace) return null;
        var state=State;
        int selected=Canvas.Selected;
        var menu=new ContextMenu { PlacementTarget=Canvas };
        void Add(string label,Action action,bool enabled=true,bool check=false)
        {
            var item=new MenuItem { Header=label,IsEnabled=enabled,IsChecked=check };
            item.Click+=(_,_)=>
            {
                if (state==State && selected==Canvas.Selected && Active==trace && !busy && !loading)
                    action();
            };
            menu.Items.Add(item);
        }
        if (selected>=0 && state.Features[selected].Protected)
        {
            Add("Unbind protected feature",()=>UnbindCurve(this,new RoutedEventArgs()));
            return menu;
        }
        var p=Canvas.View.Image(screen);
        var anchor=trace.Controls().Where(c=>c.Id.Slot is 0 or 3).MinBy(c=>(c.Position-p).Length);
        if ((anchor.Position-p).Length*Canvas.View.Scale<=9)
        {
            int index=anchor.Id.Slot==0?0:anchor.Id.Segment+1;
            bool interior=index>0 && index<trace.Parts.Length;
            if (interior)
            {
                foreach (var mode in Enum.GetValues<Tangent>())
                    Add(mode.ToString(),()=>ChangeTrace(path=>path.ConvertJoin(index,mode)),
                        check:trace.Mode(index)==mode);
                menu.Items.Add(new Separator());
            }
            Add("Remove anchor",()=>ChangeTrace(path=>path.Remove(index)),
                trace.Parts.Length>1 && (interior || selected<0));
            if (!interior && selected>=0) Refresh("Unbind before trimming an endpoint.");
        }
        else
        {
            var (part,t)=trace.Nearest(p);
            Add("Insert anchor",()=>InsertAnchor(part,t),t>0 && t<1);
        }
        return menu;
    }
}
