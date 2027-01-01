using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Editing;
using Microsoft.Win32;
using P=CurveWarp.Geometry.Point;

namespace CurveWarp.Desktop;

public partial class Editor
{
    private int referenceDrag=-1;
    private Feature? displayedFeature;

    private void UpdateTools(bool idle)
    {
        bool placing=Canvas.References!=null;
        TwoPoints.IsEnabled=idle && (Directions.IsEnabled || placing);
        TwoPoints.Tag=placing ? "ActiveTool" : null;
        ReferenceIcon.Visibility=placing ? Visibility.Collapsed : Visibility.Visible;
        ConfirmReferencesIcon.Visibility=placing ? Visibility.Visible : Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(TwoPoints,placing ? "Straighten through points" : "Two references");
        TwoPoints.ToolTip=placing ? "Straighten through points · Click or press Enter to apply. Esc cancels."
            : "Two references · Drag two points along the curve to define a straight line.";
        var feature=Canvas.Selected<0 ? null : State!.Features[Canvas.Selected];
        if (!ReferenceEquals(feature,displayedFeature))
        {
            displayedFeature=feature;
            ResetInput();
        }
        FullRadius.IsEnabled=feature?.Radius!=null;
        ClosePhoto.IsEnabled=capture==null && idle && State!=null;
        ResetAll.IsEnabled=!RadiusPending && Settled && State!.Features.Length>0;
        UpdateOutput();
    }

    private bool Settled => Idle && State!=null && Canvas.Draft==null && Canvas.First==null &&
        Canvas.References==null && !Canvas.Invalid;
    private bool RadiusPending => Radius.Text!=CurrentRadius;
    private const string RadiusHint="Press Enter in the radius box to set the value or Esc to revert.";
    private const string RadiusError="Enter a positive radius in original pixels.";

    private void UpdateOutput()
    {
        UpdateUnsavedTitle();
        UpdateHistoryButtons();
        bool desktop=capture==null && !RadiusPending;
        SaveSession.IsEnabled=desktop && Idle && State!=null && Canvas.References==null &&
            !Canvas.Invalid && (Canvas.Draft==null || Canvas.Selected<0);
        FullExport.IsEnabled=ApplyPreview.IsEnabled=desktop && Settled;
        HostApply.IsEnabled=CanApply;
        if (RadiusPending)
        {
            SaveSession.ToolTip=FullExport.ToolTip=ApplyPreview.ToolTip=HostApply.ToolTip=RadiusHint;
            return;
        }
        bool nearLimit=SaveSession.IsEnabled && SessionFile.CheckCapacity(State!,Canvas.Draft);
        SaveSession.ToolTip=nearLimit ? "Approaching the editable session limit. Save now before making more changes."
            : BindingFor(Command.Save).Hint;
        SaveSession.Content=nearLimit ? "Save soon…" : "Save session…";
        if (applyPipe!=null) HostApply.ToolTip=ApplyBlockedReason ?? (capture!.Photo.HasAlpha
            ? "Replace the active layer’s pixels and transparency in Photoshop."
            : "Apply the full-resolution correction to the background in Photoshop.");
        FullExport.ToolTip=State==null ? "Export a new full-resolution PNG or JPEG"
            : $"New {State.Photo.Width} × {State.Photo.Height} {State.Photo.Format} PNG{(State.Photo.Depth==16 || State.Photo.HasAlpha ? ", TIFF" : "")} or RGB8 JPEG · {MethodPicker.SelectedItem}";
        ApplyPreview.ToolTip=State==null ? "Save a separate RGB8 preview PNG"
            : $"New {State.Photo.RasterWidth} × {State.Photo.RasterHeight} {(State.Photo.HasAlpha ? "RGBA8" : "RGB8")} PNG, without overlays or an embedded ICC profile";
    }

    private void ToggleGrid(object sender,RoutedEventArgs e)
    {
        Canvas.ShowGrid=!Canvas.ShowGrid;
        Refresh();
    }

    private string CurrentRadius => displayedFeature is { Protected:false,Unbound:false } f
        ? f.Radius?.ToString(CultureInfo.CurrentCulture) ?? "Full" : "";

    private void ResetInput() => Radius.Text=CurrentRadius;

    private void RadiusChanged(object sender,RoutedEventArgs e)
    {
        Refresh();
        Radius.Foreground=RadiusPending ? Brushes.Gold : Brushes.White;
        if (RadiusPending || Status.Text is RadiusHint or RadiusError)
        {
            Status.Foreground=Brushes.Gainsboro;
            Status.Text=RadiusPending ? RadiusHint : "";
        }
    }

    private void CommitRadius(object sender,RoutedEventArgs e)
    {
        var input=Radius.Text.Trim();
        if (input.Equals("Full",StringComparison.OrdinalIgnoreCase)) { ClearRadius(sender,e); return; }
        if ((!double.TryParse(input,NumberStyles.Float,CultureInfo.CurrentCulture,out var r) &&
             !double.TryParse(input,NumberStyles.Float,CultureInfo.InvariantCulture,out r)) ||
            !double.IsFinite(r) || r<=0)
        {
            Refresh(RadiusError,true);
            Radius.SelectAll();
            return;
        }
        Canvas.Focus();
        ResetInput();
        Manage((s,i,t)=>s.SetRadius(i,r,t),$"Smooth influence · {r} original px · rounded ends");
    }

    private void ClearRadius(object sender,RoutedEventArgs e)
    {
        Canvas.Focus();
        ResetInput();
        Manage((s,i,t)=>s.SetRadius(i,null,t),"Restored full-photo influence.");
    }

    private void ReferenceCommand(object sender,RoutedEventArgs e)
    {
        var trace=Active!;
        if (Canvas.References==null)
        {
            Canvas.Hidden=false;
            Canvas.References=[trace.Parts[0].A,trace.Parts[^1].D];
            Canvas.Focus();
            Refresh("Drag the cyan points. Click the checkmark or press Enter to straighten. Esc cancels.");
            return;
        }
        try
        {
            var line=trace.Through(Canvas.References[0],Canvas.References[1]);
            Canvas.References=null;
            Request(line);
        }
        catch (ArgumentException ex) { Refresh(ex.Message,true); }
    }

    internal void PlaceReference(int index,P image)
    {
        var trace=Active!;
        var (part,t)=trace.Nearest(image);
        var c=trace.Parts[part];
        var q=c.At(t);
        if ((image-c.A).Length<=(image-q).Length) q=c.A;
        if ((image-c.D).Length<=(image-q).Length) q=c.D;
        Canvas.References![index]=q;
        Canvas.InvalidateVisual();
    }

    private void ResetSession(object sender,RoutedEventArgs e)
    {
        if (drawing) EndDrawing();
        Manage((s,_,_)=>new Session(s.Photo),"All curves cleared. Undo to restore.");
    }

    private async void CancelSession(object sender,RoutedEventArgs e)
    {
        if (capture==null && ClosePhoto.IsEnabled && await MayLeave()) ClearSession();
    }

    internal void ClearSession()
    {
        queue.Cancel();
        StopPreparation();
        history.Clear();
        continuation=null;
        extendStart=false;
        anchors.Clear();
        adjacent=transaction=pausedBinding=null;
        draftName=null;
        ResetInput();
        List.SelectedIndex=-1;
        List.Items.Clear();
        Canvas.Selected=referenceDrag=-1;
        Canvas.References=null;
        Canvas.Draft=null;
        Canvas.First=null;
        Canvas.State=null;
        Canvas.Preview=Canvas.Original=null;
        ResetColors();
        Canvas.ShowSources=Canvas.ShowGrid=Canvas.Hidden=Canvas.Invalid=drawing=false;
        Metadata.Text="";
        savedEdit=null;
        photoPath="";
        Title="Curve Warp";
        Refresh("Photo closed. The original file is unchanged.");
    }

    internal SaveFileDialog CreatePreviewExportDialog(Photo photo)
    {
        return new SaveFileDialog
        {
            InitialDirectory=PhotoDirectory,
            Title=$"Export preview PNG · {photo.RasterWidth} × {photo.RasterHeight} {(photo.HasAlpha ? "RGBA8" : "RGB8")} · no embedded profile",
            Filter="Preview PNG|*.png",FileName=Path.GetFileNameWithoutExtension(photoPath)+"-preview.png",OverwritePrompt=false
        };
    }

    private void ExportPreview(object sender,RoutedEventArgs e)
    {
        if (capture!=null || RadiusPending || !ApplyPreview.IsEnabled) return;
        var photo=State!.Photo;
        var dialog=CreatePreviewExportDialog(photo);
        if (ChooseImage(dialog,false) is not { } target) return;
        string path=target.Path;
        try
        {
            SavePreview(target);
            Refresh($"Saved {photo.RasterWidth} × {photo.RasterHeight} preview PNG · {path}");
        }
        catch (Exception ex) { string reason=Guidance.Failure(Work.Export,ex); Refresh(reason,true); ExportFailed(path,reason); }
    }

    internal void SavePreview(string path) => SavePreview(new ExportTarget(path));

    internal void SavePreview(ExportTarget target)
    {
        string path=target.Path;
        if (!ApplyPreview.IsEnabled || State==null || RadiusPending || !Settled)
            throw new InvalidOperationException("Finish a valid edit before saving a preview.");
        if (PhotoExport.DestinationError(path,false,allowExisting:target.Replacing) is string reason) throw new IOException(reason);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(PhotoFile.Bitmap(State.Photo,State.Pixels)));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write);
        try
        {
            using (file) encoder.Save(file);
            target.Publish(temp);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }
}
