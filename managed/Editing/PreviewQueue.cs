namespace CurveWarp.Editing;

// Called on one synchronization context. Await resumes there before publication.
public sealed class PreviewQueue<T>
{
    private record Job(long Revision,Func<CancellationToken,T> Run,Action<T> Publish,Action<Exception> Fail);
    private Job? pending;
    private CancellationTokenSource? active;
    public long Revision { get; private set; }
    public Task Drain { get; private set; }=Task.CompletedTask;

    public void Cancel()
    {
        Revision++;
        pending=null;
        active?.Cancel();
    }

    public void Submit(Func<CancellationToken,T> run,Action<T> publish,Action<Exception> fail)
    {
        Cancel();
        pending=new(Revision,run,publish,fail);
        if (active==null) Drain=Process();
    }

    private async Task Process()
    {
        while (pending is { } job)
        {
            pending=null;
            using var source=new CancellationTokenSource();
            active=source;
            T result;
            try { result=await Task.Run(()=>job.Run(source.Token),source.Token); }
            catch (Exception e)
            {
                if (Revision==job.Revision) job.Fail(e);
                continue;
            }
            finally { active=null; }
            if (Revision==job.Revision) job.Publish(result);
        }
    }
}
