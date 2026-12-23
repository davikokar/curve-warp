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
        GridButton.IsEnabled=!loading && State!=null && !Canvas.Compare;
        GridButton.Background=Canvas.ShowGrid?Brushes.SteelBlue:Brushes.DimGray;
        TwoPoints.Content=Canvas.References==null ? "Two references…" : "Straighten through points";
        TwoPoints.IsEnabled=idle && (Directions.IsEnabled || Canvas.References!=null);
        InfluenceControls.IsEnabled=Directions.IsEnabled;
        var feature=Canvas.Selected<0 ? null : State!.Features[Canvas.Selected];
        if (!ReferenceEquals(feature,displayedFeature))
        {
            displayedFeature=feature;
            ResetInput();
        }
        FullRadius.IsEnabled=feature?.Radius!=null;
        ClosePhoto.IsEnabled=idle && State!=null;
        bool settled=ClosePhoto.IsEnabled && Canvas.Draft==null && Canvas.First==null &&
            Canvas.References==null && !Canvas.Invalid;
        HostApply.IsEnabled=settled && CanApply;
        ResetAll.IsEnabled=settled && State!.Features.Length>0;
        FullExport.IsEnabled=ApplyPreview.IsEnabled=settled;
        FullExport.ToolTip=State==null ? "Export a new full-resolution PNG or JPEG"
            : $"New {State.Photo.Width} × {State.Photo.Height} {State.Photo.Format} PNG{(State.Photo.Depth==16 || State.Photo.HasAlpha ? ", TIFF" : "")} or RGB8 JPEG · {MethodPicker.SelectedItem}";
        ApplyPreview.ToolTip=State==null ? "Save a separate RGB8 preview PNG"
            : $"New {State.Photo.RasterWidth} × {State.Photo.RasterHeight} {(State.Photo.HasAlpha ? "RGBA8" : "RGB8")} PNG, without overlays or profile";
    }

    private void ToggleGrid(object sender,RoutedEventArgs e)
    {
        Canvas.ShowGrid=!Canvas.ShowGrid;
        Refresh();
    }

    private string CurrentRadius => displayedFeature is { Protected:false } f
        ? f.Radius?.ToString(CultureInfo.CurrentCulture) ?? "Full" : "";

    private void ResetInput() => Radius.Text=CurrentRadius;

    private void RadiusChanged(object sender,RoutedEventArgs e)
    {
        if (applyPipe!=null) HostApply.IsEnabled=CanApply;
        Radius.Foreground=Radius.Text==CurrentRadius ? Brushes.White : Brushes.Gold;
    }

    private void CommitRadius(object sender,RoutedEventArgs e)
    {
        var input=Radius.Text.Trim();
        if (input.Equals("Full",StringComparison.OrdinalIgnoreCase)) { ClearRadius(sender,e); return; }
        if ((!double.TryParse(input,NumberStyles.Float,CultureInfo.CurrentCulture,out var r) &&
             !double.TryParse(input,NumberStyles.Float,CultureInfo.InvariantCulture,out r)) ||
            !double.IsFinite(r) || r<=0)
        {
            Refresh("Enter a positive radius in original pixels.",true);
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
            Refresh("Drag the cyan points along the curve. Enter straightens through them. Esc cancels.");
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
        drawing=false;
        anchors.Clear();
        Manage((s,_,_)=>new Session(s.Photo),"All curves cleared. Undo to restore.");
    }

    private void CancelSession(object sender,RoutedEventArgs e)
    {
        if (capture!=null) return;
        if ((State!.Features.Length>0 || Canvas.First!=null || history.CanRedo) &&
            MessageBox.Show(this,"Discard all curves and editing history?","Cancel session",
                MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK) return;
        ClearSession();
    }

    internal void ClearSession()
    {
        queue.Cancel();
        StopPreparation();
        history.Clear();
        anchors.Clear();
        adjacent=transaction=null;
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
        photoName="";
        Title="Curve Warp";
        Refresh("Session cancelled. The original file is unchanged.");
    }

    private void ExportPreview(object sender,RoutedEventArgs e)
    {
        if (capture!=null) return;
        var photo=State!.Photo;
        var dialog=new SaveFileDialog
        {
            Title=$"Save preview only · {photo.RasterWidth} × {photo.RasterHeight} {(photo.HasAlpha ? "RGBA8" : "RGB8")} · no embedded profile",
            Filter="Preview PNG|*.png",FileName="Curve Warp preview.png",OverwritePrompt=false
        };
        if (ChooseNewImage(dialog,false) is not string path) return;
        try
        {
            SavePreview(path);
            Refresh($"Saved {photo.RasterWidth} × {photo.RasterHeight} preview PNG · {path}");
        }
        catch (Exception ex) { Refresh(ex.Message,true); ExportFailed(path,ex.Message); }
    }

    internal void SavePreview(string path)
    {
        if (!ApplyPreview.IsEnabled || State==null || Canvas.Invalid || busy)
            throw new InvalidOperationException("Finish a valid edit before saving a preview.");
        if (PhotoExport.DestinationError(path,false) is string reason) throw new IOException(reason);
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(PhotoFile.Bitmap(State.Photo,State.Pixels)));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write);
        try
        {
            using (file) encoder.Save(file);
            File.Move(temp,path);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }
}
