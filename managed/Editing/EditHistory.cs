using CurveWarp.Geometry;
using CurveWarp.Imaging;

namespace CurveWarp.Editing;

// Selection travels with a command. Viewport and comparison are independent.
public sealed record EditState(Session.Checkpoint Session,int Selected,Trace? Draft=null,
    Point? First=null,bool Drawing=false,Interpolation Method=Interpolation.CatmullRom,bool AntiAlias=true,
    bool ProtectDraft=false,string? DraftName=null);

// Single UI writer. Rapid navigation moves the requested cursor ahead of the
// published one. Only the winning preview revision may confirm that move.
public sealed class EditHistory
{
    public const int Capacity=50;
    private readonly List<(EditState Before,EditState After)> entries=new();
    private int published,requested;
    public bool CanUndo => requested>0;
    public bool CanRedo => requested<entries.Count;
    public bool Pending => requested!=published;

    public void Clear()
    {
        entries.Clear();
        published=requested=0;
    }

    public void Record(EditState before,EditState after)
    {
        if (Pending) throw new InvalidOperationException("History restore in progress.");
        if (before.Session==after.Session && before.First==after.First && !SamplingChanged(before,after) &&
            before.Drawing==after.Drawing && before.ProtectDraft==after.ProtectDraft && before.DraftName==after.DraftName &&
            Same(before.Draft,after.Draft)) return;
        entries.RemoveRange(published,entries.Count-published);
        entries.Add((before,after));
        if (entries.Count>Capacity) entries.RemoveAt(0);
        requested=published=entries.Count;
    }

    public static bool Same(Trace? a,Trace? b) => a==b ||
        (a!=null && b!=null && a.Parts.AsSpan().SequenceEqual(b.Parts.AsSpan()) &&
         a.Knots.AsSpan().SequenceEqual(b.Knots.AsSpan()) && a.Modes.AsSpan().SequenceEqual(b.Modes.AsSpan()));

    public EditState Move(bool redo)
    {
        if (redo ? !CanRedo : !CanUndo) throw new InvalidOperationException("No history in this direction.");
        return redo ? entries[requested++].After : entries[--requested].Before;
    }

    public void Confirm() => published=requested;
    public void Cancel() => requested=published;

    private static bool SamplingChanged(EditState before,EditState after) =>
        before.Method!=after.Method || before.AntiAlias!=after.AntiAlias;

    // Finishing or cancelling a drawing removes its local anchor steps. Keep
    // applied sampling commands without bringing the unfinished trace back.
    public void KeepSampling(EditHistory destination,EditState baseline)
    {
        EditState WithSampling(EditState state) =>
            baseline with { Method=state.Method,AntiAlias=state.AntiAlias };
        foreach (var (before,after) in entries.Take(published))
            if (SamplingChanged(before,after))
                destination.Record(WithSampling(before),WithSampling(after));
    }

    // Discard a finished but unbound trace and its refinements together.
    public void DiscardTrace()
    {
        while (CanUndo)
        {
            var entry=entries[requested-1];
            if (entry.After.Draft==null || entry.Before.Session!=entry.After.Session) break;
            requested--;
        }
        var changes=entries.GetRange(requested,published-requested);
        Confirm();
        foreach (var (before,after) in changes)
            if (SamplingChanged(before,after))
                Record(before with { Draft=null,First=null,ProtectDraft=false },
                    after with { Draft=null,First=null,ProtectDraft=false });
    }
}
