using System.IO;
using System.Windows;
using CurveWarp.Editing;
using Microsoft.Win32;

namespace CurveWarp.Desktop;

public partial class Editor
{
    private const string SessionExtension=".curvewarp";
    private const string SessionFilter="Curve Warp session|*"+SessionExtension;
    private static bool IsSessionPath(string path) =>
        string.Equals(Path.GetExtension(path),SessionExtension,StringComparison.OrdinalIgnoreCase);
    private string photoPath="";
    private string PhotoDirectory => Path.GetDirectoryName(photoPath) ?? "";
    private CancellationTokenSource? sessionWork;

    private async void StoreSession(object sender,RoutedEventArgs e)
    {
        if (RadiusPending)
        {
            Refresh(RadiusHint,true);
            return;
        }
        if (!SaveSession.IsEnabled) return;
        await PickAndSaveSession();
    }

    internal SaveFileDialog CreateSessionSaveDialog() => new()
    {
        Title="Save editable session",Filter=SessionFilter,DefaultExt=SessionExtension,
        InitialDirectory=PhotoDirectory,
        FileName=Path.GetFileNameWithoutExtension(photoPath)+SessionExtension,
        OverwritePrompt=true
    };

    private async Task<bool> PickAndSaveSession()
    {
        var dialog=CreateSessionSaveDialog();
        if (dialog.ShowDialog(this)!=true) return false;
        return await SaveSessionFile(dialog.FileName,File.Exists(dialog.FileName));
    }

    private async void LoadSession(object sender,RoutedEventArgs e)
    {
        if (!OpenSession.IsEnabled) return;
        var picker=new OpenFileDialog { Title="Open editable session",Filter=SessionFilter };
        if (picker.ShowDialog(this)==true) await OpenSavedSession(picker.FileName);
    }

    private async Task OpenSavedSession(string path,Func<SessionFile,string?>? locate=null)
    {
        if (capture!=null || !OpenSession.IsEnabled || !await MayLeave()) return;
        await OpenSessionFile(path,locate ?? LocateOriginal);
    }

    private string? LocateOriginal(SessionFile file)
    {
        if (State!=null && MessageBox.Show(this,
            "The open photograph does not match. Locate the unchanged original to continue?",
            "Different photograph",MessageBoxButton.OKCancel,MessageBoxImage.Warning)!=MessageBoxResult.OK)
            return null;
        var photo=new OpenFileDialog
        {
            Title=$"Locate original · {file.OriginalName} · {file.Width} × {file.Height}",
            Filter=PhotoFile.Filter
        };
        return photo.ShowDialog(this)==true?photo.FileName:null;
    }

    // Photoshop does not save replay files. Its editing limits are independent.
    private Session CheckSession(Session candidate,Trace? draft=null)
    {
        if (capture==null) SessionFile.CheckCapacity(candidate,draft);
        return candidate;
    }

    private bool AcceptDraft(Trace candidate)
    {
        try { CheckSession(State!,candidate); return true; }
        catch (SessionLimitException error) { Refresh(error.Message,true); return false; }
    }

    private bool retainInspection;
    private async Task<bool> RunSessionWork(Work work,string message,Func<CancellationToken,Task<string>> operation,
        Action<string>? onFailure=null,bool keepInspection=false,string cancelLabel="Cancel")
    {
        using var stop=new CancellationTokenSource();
        CancelOperation.Content=cancelLabel;
        CancelOperation.Visibility=Visibility.Visible;
        sessionWork=stop;
        retainInspection=keepInspection;
        loading=true;
        Refresh(message+" Esc cancels.");
        try { Refresh(await operation(stop.Token)); return true; }
        catch (OperationCanceledException) { Refresh("Cancelled. The current session is unchanged."); }
        catch (Exception ex)
        {
            string reason=Guidance.Failure(work,ex);
            Refresh(reason,true);
            onFailure?.Invoke(reason);
        }
        finally
        {
            CancelOperation.Visibility=Visibility.Collapsed;
            sessionWork=null;
            retainInspection=false;
            loading=false;
            Refresh();
        }
        return false;
    }

    internal Task<bool> SaveSessionFile(string path,bool replace=false)
    {
        if (!SaveSession.IsEnabled || RadiusPending) throw new InvalidOperationException("Finish the edit before saving.");
        // Extensions can contain refined cubics. Reopen them as editable finished traces.
        var document=new SessionDocument(State!,Canvas.Selected,Canvas.Draft,Canvas.First,DrawingNew,
            Canvas.ShowGrid,Canvas.ShowSources,Canvas.Hidden,Method,AntiAlias.IsChecked==true,Canvas.Draft==null ? null : draftName);
        var snapshot=CurrentEdit();
        string sourceName=Path.GetFileName(photoPath);
        return RunSessionWork(Work.Save,"Saving and verifying the correction…",async token=>
        {
            await Task.Run(()=>SessionFile.Save(path,sourceName,document,token,replace),token);
            savedEdit=snapshot;
            Title="Curve Warp · "+Path.GetFileName(path);
            return "Session saved. Keep the original photograph to reopen it.";
        },cancelLabel:"Cancel save");
    }

    private static Photo? FindOriginal(string candidate,SessionFile file,Photo? current,CancellationToken token)
    {
        if (current!=null && file.Matches(current)) return current;
        token.ThrowIfCancellationRequested();

        if (!PhotoFile.SupportsPath(candidate)) return null;
        try
        {
            if ((File.GetAttributes(candidate) & (FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
                return null;
            var photo=PhotoFile.Load(candidate,token);
            return file.Matches(photo) ? photo : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            NotSupportedException or FormatException or ArgumentException or InvalidDataException or
            System.Runtime.InteropServices.COMException)
        {
            // A missing or unreadable neighbor should still allow manual location.
            return null;
        }
    }

    internal Task OpenSessionFile(string path,Func<SessionFile,string?> locate)
    {
        if (!OpenSession.IsEnabled) throw new InvalidOperationException("Finish the edit before opening a session.");
        var current=State?.Photo;
        string sourcePath=photoPath;
        return RunSessionWork(Work.Load,"Checking the session and original photograph…",async token=>
        {
            var file=await Task.Run(()=>SessionFile.Open(path),token);
            // SessionFile validates OriginalName as a basename. Only try that one sibling.
            var candidate=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,file.OriginalName);
            var matched=await Task.Run(()=>FindOriginal(candidate,file,current,token),token);
            token.ThrowIfCancellationRequested();
            if (matched==null)
            {
                var chosen=locate(file) ?? throw new OperationCanceledException();
                sourcePath=chosen;
                matched=await Task.Run(()=>PhotoFile.Load(chosen,token),token);
            }
            else if (matched!=current) sourcePath=candidate;
            token.ThrowIfCancellationRequested();
            Refresh("Restoring curves and checking the preview… Esc cancels.");
            var result=await Task.Run(()=>
            {
                var photo=matched;
                var doc=file.Restore(photo,token);
                var original=PhotoFile.Bitmap(photo,photo.Original);
                var preview=doc.State.Map.Identity ? original : PhotoFile.Bitmap(photo,doc.State.Pixels);
                return (doc,original,preview);
            },token);
            token.ThrowIfCancellationRequested();
            var saved=result.doc;
            SetPhoto(saved.State,result.original,sourcePath);
            RestoreSampling(saved.Method,saved.AntiAlias);
            drawing=saved.Drawing;
            Canvas.First=saved.First;
            Canvas.Draft=saved.Draft;
            draftName=saved.DraftName;
            Canvas.ShowGrid=saved.Grid;
            Canvas.ShowSources=saved.Sources;
            Canvas.Hidden=saved.Hidden;
            DisplayFeatures(new(saved.State,result.preview),saved.Selected);
            savedEdit=CurrentEdit();
            Title="Curve Warp · "+Path.GetFileName(path);
            if (saved.Drawing && !file.UsesLegacyDefaults)
                return "Trace reopened in Draw line. Choose Draw protection before finishing to lock it instead.";
            return file.UsesLegacyDefaults
                ? "Version 1 did not record sampling settings. Using bicubic (Catmull–Rom) with anti-aliasing on."
                : "Session reopened. Preview verified and sampling settings restored.";
        });
    }
}
