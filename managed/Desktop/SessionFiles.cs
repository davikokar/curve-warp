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
        if (!SaveSession.IsEnabled) return;
        if (Radius.Text!=CurrentRadius)
        {
            Refresh("Set the edited radius or press Esc in the radius box before saving.",true);
            return;
        }
        var dialog=new SaveFileDialog
        {
            Title="Save editable session",Filter=SessionFilter,DefaultExt=".curvewarp",
            FileName=Path.GetFileNameWithoutExtension(photoName)+".curvewarp",OverwritePrompt=true
        };
        if (dialog.ShowDialog(this)==true)
            await SaveSessionFile(dialog.FileName,File.Exists(dialog.FileName));
    }

    private async void LoadSession(object sender,RoutedEventArgs e)
    {
        if (!OpenSession.IsEnabled) return;
        var picker=new OpenFileDialog { Title="Open editable session",Filter=SessionFilter };
        if (picker.ShowDialog(this)!=true) return;
        if (State!=null && (State.Features.Length>0 || Canvas.First!=null || history.CanRedo) &&
            MessageBox.Show(this,"Replace the current correction and history if the saved session opens successfully?",
                "Open session",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)
            return;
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

    private bool retainInspection;
    private async Task RunSessionWork(string message,Func<CancellationToken,Task<string>> operation,
        Action<string>? onFailure=null,bool keepInspection=false)
    {
        using var stop=new CancellationTokenSource();
        sessionWork=stop;
        retainInspection=keepInspection;
        loading=true;
        Refresh(message+" Esc cancels.");
        try { Refresh(await operation(stop.Token)); }
        catch (OperationCanceledException) { Refresh("Cancelled. The current session is unchanged."); }
        catch (Exception ex)
        {
            string reason=ex.GetBaseException().Message;
            Refresh(reason,true);
            onFailure?.Invoke(reason);
        }
        finally
        {
            sessionWork=null;
            retainInspection=false;
            loading=false;
            Refresh();
        }
    }

    internal Task SaveSessionFile(string path,bool replace=false)
    {
        if (!SaveSession.IsEnabled) throw new InvalidOperationException("Finish the edit before saving.");
        var document=new SessionDocument(State!,Canvas.Selected,Canvas.Draft,Canvas.First,drawing,
            Canvas.ShowGrid,Canvas.ShowSources,Canvas.Hidden);
        string sourceName=photoName;
        return RunSessionWork("Saving and verifying the correction…",async token=>
        {
            await Task.Run(()=>SessionFile.Save(path,sourceName,document,token,replace),token);
            Title="Curve Warp · "+Path.GetFileName(path);
            return "Session saved. Keep the original photograph to reopen it.";
        });
    }

    internal Task OpenSessionFile(string path,Func<SessionFile,string?> locate)
    {
        if (!OpenSession.IsEnabled) throw new InvalidOperationException("Finish the edit before opening a session.");
        var current=State?.Photo;
        string name=photoName;
        return RunSessionWork("Checking the session and original photograph…",async token=>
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
            drawing=saved.Drawing;
            Canvas.First=saved.First;
            Canvas.Draft=saved.Draft;
            Canvas.ShowGrid=saved.Grid;
            Canvas.ShowSources=saved.Sources;
            Canvas.Hidden=saved.Hidden;
            DisplayFeatures(new(saved.State,result.preview),saved.Selected);
            Title="Curve Warp · "+Path.GetFileName(path);
            return "Session reopened. Preview verified against the saved correction.";
        });
    }
}
