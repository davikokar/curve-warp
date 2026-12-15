using CurveWarp.Geometry;

namespace CurveWarp.Editing;

// Selection travels with a command. Viewport and comparison are independent.
public sealed record EditState(Session.Checkpoint Session,int Selected,Trace? Draft=null,
    Point? First=null,bool Drawing=false);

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
        if (before.Session==after.Session && before.First==after.First &&
            before.Drawing==after.Drawing && Same(before.Draft,after.Draft)) return;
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

    // Discard a finished but unbound trace and its refinements together.
    public void DiscardTrace()
    {
        while (CanUndo)
        {
            var entry=entries[requested-1];
            if (entry.After.Draft==null || entry.Before.Session!=entry.After.Session) break;
            requested--;
        }
        Confirm();
    }
}
