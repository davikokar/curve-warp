using System.IO;
using System.Windows;
using CurveWarp.Editing;
using Microsoft.Win32;

namespace CurveWarp.Desktop;

public partial class Editor
{
    private const string SessionFilter="Curve Warp session|*.curvewarp";
    private string photoName="";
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

    private async Task<bool> PickAndSaveSession()
    {
        var dialog=new SaveFileDialog
        {
            Title="Save editable session",Filter=SessionFilter,DefaultExt=".curvewarp",
            FileName=Path.GetFileNameWithoutExtension(photoName)+".curvewarp",OverwritePrompt=true
        };
        if (dialog.ShowDialog(this)!=true) return false;
        return await SaveSessionFile(dialog.FileName,File.Exists(dialog.FileName));
    }

    private async void LoadSession(object sender,RoutedEventArgs e)
    {
        if (!OpenSession.IsEnabled) return;
        var picker=new OpenFileDialog { Title="Open editable session",Filter=SessionFilter };
        if (picker.ShowDialog(this)!=true) return;
        if (!await MayLeave()) return;
        await OpenSessionFile(picker.FileName,file=>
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
        });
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
        string sourceName=photoName;
        return RunSessionWork(Work.Save,"Saving and verifying the correction…",async token=>
        {
            await Task.Run(()=>SessionFile.Save(path,sourceName,document,token,replace),token);
            savedEdit=snapshot;
            Title="Curve Warp · "+Path.GetFileName(path);
            return "Session saved. Keep the original photograph to reopen it.";
        },cancelLabel:"Cancel save");
    }

    internal Task OpenSessionFile(string path,Func<SessionFile,string?> locate)
    {
        if (!OpenSession.IsEnabled) throw new InvalidOperationException("Finish the edit before opening a session.");
        var current=State?.Photo;
        string name=photoName;
        return RunSessionWork(Work.Load,"Checking the session and original photograph…",async token=>
        {
            var file=await Task.Run(()=>SessionFile.Open(path),token);
            bool matches=current!=null && await Task.Run(()=>file.Matches(current),token);
            token.ThrowIfCancellationRequested();
            string? chosen=null;
            if (!matches)
            {
                chosen=locate(file) ?? throw new OperationCanceledException();
                name=Path.GetFileName(chosen);
            }
            Refresh("Restoring curves and checking the preview… Esc cancels.");
            var result=await Task.Run(()=>
            {
                var photo=chosen==null?current!:PhotoFile.Load(chosen,token);
                var doc=file.Restore(photo,token);
                var original=PhotoFile.Bitmap(photo,photo.Original);
                var preview=doc.State.Map.Identity ? original : PhotoFile.Bitmap(photo,doc.State.Pixels);
                return (doc,original,preview);
            },token);
            token.ThrowIfCancellationRequested();
            var saved=result.doc;
            SetPhoto(saved.State,result.original,name);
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
