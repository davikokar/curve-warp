using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Deformation;
using CurveWarp.Editing;
using CurveWarp.Imaging;

namespace CurveWarp.Desktop;

internal record InspectionFrame(Int32Rect Bounds,BitmapSource Original,BitmapSource Corrected,BitmapSource? Baseline);

public partial class Editor
{
    private readonly PreviewQueue<InspectionFrame> inspection=new();
    internal Task InspectionPending => inspection.Drain;
    private InspectionSource? inspectionSource;
    private (Mapping Map,Int32Rect Bounds,Interpolation Method,bool AntiAlias)? requestedDetail;
    private Interpolation Method => (Interpolation)MethodPicker.SelectedIndex;

    private void UpdateBaseline()
    {
        Baseline.IsEnabled=Canvas.Detail?.Baseline!=null && !Canvas.Compare;
        if (!Baseline.IsEnabled) Canvas.ShowBaseline=false;
        Baseline.Content=Canvas.ShowBaseline ? "Bicubic shown" : "Hold for bicubic";
    }

    private void ShowBaseline(object sender,RoutedEventArgs e)
    {
        if (!Baseline.IsEnabled) return;
        Canvas.ShowBaseline=true;
        UpdateBaseline();
        Canvas.InvalidateVisual();
    }

    private void HideBaseline(object sender,EventArgs e)
    {
        if (!Canvas.ShowBaseline) return;
        Canvas.ShowBaseline=false;
        UpdateBaseline();
        Canvas.InvalidateVisual();
    }

    // A single serial worker owns the decoded source. Dropping this holder also
    // makes a cancelled decode unreachable when its worker exits.
    private sealed class InspectionSource(Photo photo)
    {
        public Photo Photo => photo;
        private byte[]? pixels;

        public InspectionFrame Read(Mapping map,Int32Rect rect,Interpolation method,bool antiAlias,CancellationToken token)
        {
            if (pixels==null)
            {
                PhotoExport.CheckMemory(photo.Width,photo.Height,
                    GC.GetGCMemoryInfo().TotalAvailableMemoryBytes-GC.GetTotalMemory(false));
                pixels=PhotoExport.DecodeForDisplay(photo,token);
            }
            int stride=3*rect.Width;
            BitmapSource Bitmap(byte[] rgb)
            {
                var bitmap=BitmapSource.Create(rect.Width,rect.Height,96,96,PixelFormats.Rgb24,null,rgb,stride);
                bitmap.Freeze();
                return bitmap;
            }
            var crop=new byte[checked(stride*rect.Height)];
            for (int y=0;y<rect.Height;y++)
            {
                token.ThrowIfCancellationRequested();
                Buffer.BlockCopy(pixels,3*((rect.Y+y)*photo.Width+rect.X),crop,y*stride,stride);
            }
            var original=Bitmap(crop);
            BitmapSource Render(Interpolation kernel) => Bitmap(FinalRenderer.RenderRegion(map,pixels,
                rect.X,rect.Y,rect.Width,rect.Height,token,method:kernel,antiAlias:antiAlias));
            var corrected=map.Identity ? original : Render(method);
            var baseline=map.Identity || method==Interpolation.CatmullRom ? null : Render(Interpolation.CatmullRom);
            return new(rect,original,corrected,baseline);
        }
    }

    private void StopInspection(bool release=true)
    {
        if (release) inspectionSource=null;
        DetailStatus.Text="";
        if (requestedDetail==null) return;
        inspection.Cancel();
        requestedDetail=null;
        Canvas.Detail=null;
        DetailStatus.ToolTip=null;
        RenderOptions.SetBitmapScalingMode(Canvas,BitmapScalingMode.HighQuality);
    }

    private void UpdateInspection()
    {
        var dpi=VisualTreeHelper.GetDpi(Canvas);
        var view=Canvas.View;
        if (State is not { } state || loading || view.Scale*dpi.DpiScaleX<1-1e-9 ||
            Canvas.ActualWidth<=0 || Canvas.ActualHeight<=0)
        {
            StopInspection();
            return;
        }
        var photo=state.Photo;
        if (inspectionSource?.Photo!=photo) StopInspection();
        if (busy || drag!=null || pan!=null)
        {
            StopInspection(false);
            DetailStatus.Text="Preview";
            return;
        }
        // Keep pixel boundaries on physical screen pixels at actual size.
        if (Math.Abs(view.Scale*dpi.DpiScaleX-1)<1e-9)
        {
            var origin=view.Origin;
            Canvas.View=view=new(view.Scale,new(Math.Round(origin.X*dpi.DpiScaleX)/dpi.DpiScaleX,
                Math.Round(origin.Y*dpi.DpiScaleY)/dpi.DpiScaleY));
        }
        var start=view.Image(default);
        var end=view.Image(new(Canvas.ActualWidth,Canvas.ActualHeight));
        int left=(int)Math.Clamp(Math.Floor(start.X),0,photo.Width);
        int top=(int)Math.Clamp(Math.Floor(start.Y),0,photo.Height);
        int right=(int)Math.Clamp(Math.Ceiling(end.X),0,photo.Width);
        int bottom=(int)Math.Clamp(Math.Ceiling(end.Y),0,photo.Height);
        if (right<=left || bottom<=top)
        {
            StopInspection(false);
            return;
        }
        var rect=new Int32Rect(left,top,right-left,bottom-top);
        var map=state.Map;
        var method=Method;
        bool antiAlias=AntiAlias.IsChecked==true;
        if (requestedDetail==(map,rect,method,antiAlias)) return;
        StopInspection(false);
        var source=inspectionSource??=new(photo);
        requestedDetail=(map,rect,method,antiAlias);
        DetailStatus.Text="Refining…";
        inspection.Submit(token=>source.Read(map,rect,method,antiAlias,token),frame=>
        {
            Canvas.Detail=frame;
            UpdateBaseline();
            RenderOptions.SetBitmapScalingMode(Canvas,BitmapScalingMode.NearestNeighbor);
            DetailStatus.Text="Full resolution";
            Canvas.InvalidateVisual();
        },error=>
        {
            DetailStatus.Text="Preview only";
            DetailStatus.ToolTip=error.GetBaseException().Message;
        },delayMs:90);
    }
}
