using System.Collections.Immutable;
using System.ComponentModel;
using System.Windows;
using CurveWarp.Editing;
using CurveWarp.Imaging;
using Trace=CurveWarp.Editing.Trace;

namespace CurveWarp.Desktop;

public partial class Editor
{
    // History restores the immutable feature array. Keep no pixels, meshes or factors alive
    // just to recognise a saved correction. Selection and viewing aids are transient.
    private sealed record SavedEdit(ImmutableArray<Feature> Features,Trace? Draft,
        Geometry.Point? First,bool Drawing,Interpolation Method,bool AntiAlias);
    private SavedEdit? savedEdit;
    private TaskCompletionSource<MessageBoxResult>? leaveChoice;
    private bool closeApproved;

    private SavedEdit CurrentEdit() => new(State!.Features,Canvas.Draft,Canvas.First,
        DrawingNew && Canvas.First!=null,Method,AntiAlias.IsChecked==true);

    internal bool HasUnsavedWork
    {
        get
        {
            if (State==null || savedEdit is not { } saved) return false;
            return RadiusPending || Canvas.References!=null || State.Features!=saved.Features ||
                Canvas.First!=saved.First || !EditHistory.Same(Canvas.Draft,saved.Draft) ||
                (DrawingNew && Canvas.First!=null)!=saved.Drawing ||
                Method!=saved.Method || AntiAlias.IsChecked!=saved.AntiAlias;
        }
    }

    private void UpdateUnsavedTitle()
    {
        if (capture!=null) return;
        const string marker=" *";
        bool marked=Title.EndsWith(marker,StringComparison.Ordinal);
        if (marked!=HasUnsavedWork) Title=marked ? Title[..^marker.Length] : Title+marker;
    }

    private void ResolveLeave(object sender,RoutedEventArgs e) =>
        leaveChoice?.TrySetResult(sender==LeaveSave ? MessageBoxResult.Yes :
            sender==LeaveDiscard ? MessageBoxResult.No : MessageBoxResult.Cancel);

    // An in-window decision keeps the host cancellation pipe responsive.
    internal async Task<bool> MayLeave(Func<Task<bool>>? save=null)
    {
        FinishRename();
        if (leaveChoice!=null || loading || busy || drag!=null || pan!=null || referenceDrag>=0) return false;
        if (!HasUnsavedWork) return true;
        bool desktop=capture==null;
        bool canSave=desktop && SaveSession.IsEnabled;
        LeaveHeading.Text=desktop ? "Save changes to this session?" : "Discard changes and return to Photoshop?";
        LeaveDetail.Text=!desktop ? "Photoshop will keep the original pixels. Cancel to continue editing."
            : canSave ? "Save a .curvewarp file to keep your editable curves and settings. Exporting an image does not save the session."
            : RadiusPending ? RadiusHint+" Cancel to continue editing."
            : "Cancel to finish or correct the current edit before saving. Discard will lose all unsaved changes.";
        LeaveSave.Visibility=desktop ? Visibility.Visible : Visibility.Collapsed;
        LeaveSave.IsEnabled=canSave;
        leaveChoice=new(TaskCreationOptions.RunContinuationsAsynchronously);
        Workspace.IsEnabled=false;
        LeavePrompt.Visibility=Visibility.Visible;
        LeaveCancel.Focus();
        var choice=await leaveChoice.Task;
        leaveChoice=null;
        LeavePrompt.Visibility=Visibility.Collapsed;
        Workspace.IsEnabled=true;
        if (closeApproved) return false;
        if (RadiusPending) Radius.Focus(); else Canvas.Focus();
        if (choice==MessageBoxResult.Yes && canSave) return await (save ?? PickAndSaveSession)() && !HasUnsavedWork;
        return choice==MessageBoxResult.No;
    }

    private async void ProtectWindowClose(object? sender,CancelEventArgs e)
    {
        if (closeApproved || CompletedOutput!=null || DiagnosticMode!=0 || !IsVisible) return;
        if (HelpPanel.Visibility==Visibility.Visible) { e.Cancel=true; ToggleShortcuts(this,new RoutedEventArgs()); return; }
        if (leaveChoice!=null) { e.Cancel=true; return; }
        if (loading || busy || drag!=null || pan!=null || referenceDrag>=0)
        {
            e.Cancel=true;
            Refresh("Finish the current operation or press Esc to cancel it before closing.");
            return;
        }
        FinishRename();
        if (!HasUnsavedWork) return;
        e.Cancel=true;
        if (await MayLeave()) CloseWithoutSaving();
    }

    internal void CloseWithoutSaving()
    {
        closeApproved=true;
        leaveChoice?.TrySetResult(MessageBoxResult.Cancel);
        Close();
    }
}
