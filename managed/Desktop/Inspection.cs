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
    private bool inspectionFailed;
    internal Array? InspectionPixels => inspectionSource?.Decoded?.Pixels;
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
    private sealed class InspectionSource(Photo photo,Array? captured=null)
    {
        public Photo Photo => photo;
        private volatile Array? cached=captured;
        public PhotoExport.Decoded? Decoded => cached is { } pixels ? new(photo,pixels) : null;

        public InspectionFrame Read(Mapping map,Int32Rect rect,Interpolation method,bool antiAlias,DisplayTransform? colors,CancellationToken token)
            => photo.Depth==16 ? ReadPixels<ushort>(map,rect,method,antiAlias,colors,token)
                              : ReadPixels<byte>(map,rect,method,antiAlias,colors,token);

        private InspectionFrame ReadPixels<T>(Mapping map,Int32Rect rect,Interpolation method,bool antiAlias,
            DisplayTransform? colors,CancellationToken token) where T : unmanaged, IEquatable<T>
        {
            if (cached==null)
            {
                PhotoExport.CheckMemory(photo.Width,photo.Height,
                    PhotoExport.Available(),photo.Depth,photo.HasAlpha);
                cached=PhotoExport.Decode<T>(photo,token,out _,true);
            }
            var pixels=(T[])cached;
            int stride=photo.Channels*rect.Width;
            BitmapSource Bitmap(T[] samples)
            {
                var rgb=colors!=null ? colors.Convert(samples,photo.HasAlpha,token) :
                    samples is ushort[] words ? PhotoExport.ToRgb8(words,token,photo.HasAlpha) : (byte[])(Array)samples;
                var bitmap=BitmapSource.Create(rect.Width,rect.Height,96,96,photo.HasAlpha ? PixelFormats.Bgra32 : PixelFormats.Rgb24,null,rgb,stride);
                bitmap.Freeze();
                return bitmap;
            }
            var crop=new T[checked(stride*rect.Height)];
            for (int y=0;y<rect.Height;y++)
            {
                token.ThrowIfCancellationRequested();
                Array.Copy(pixels,photo.Channels*((rect.Y+y)*photo.Width+rect.X),crop,y*stride,stride);
            }
            var original=Bitmap(crop);
            BitmapSource Render(Interpolation kernel) => Bitmap(FinalRenderer.RenderRegion(map,pixels,
                rect.X,rect.Y,rect.Width,rect.Height,token,method:kernel,antiAlias:antiAlias,alpha:photo.HasAlpha));
            var corrected=map.Identity ? original : Render(method);
            var baseline=map.Identity || method==Interpolation.CatmullRom ? null : Render(Interpolation.CatmullRom);
            return new(rect,original,corrected,baseline);
        }
    }

    private void StopInspection(bool release=true)
    {
        if (release) inspectionSource=null;
        inspectionFailed=false;
        DetailStatus.Text="";
        DetailStatus.ToolTip=null;
        if (requestedDetail==null) return;
        inspection.Cancel();
        requestedDetail=null;
        Canvas.Detail=null;
        RenderOptions.SetBitmapScalingMode(Canvas,BitmapScalingMode.HighQuality);
    }

    private void FastPreview()
    {
        DetailStatus.Text="Fast preview";
        DetailStatus.ToolTip="Editing uses a fast preview. At 100% or above, inspection uses the final sampling settings.";
    }

    private void UpdateInspection()
    {
        var dpi=VisualTreeHelper.GetDpi(Canvas);
        var view=Canvas.View;
        if (State is not { } state || loading || view.Scale*dpi.DpiScaleX<1-1e-9 ||
            Canvas.ActualWidth<=0 || Canvas.ActualHeight<=0)
        {
            StopInspection(!retainInspection);
            if (State!=null && !loading) FastPreview();
            return;
        }
        var photo=state.Photo;
        if (inspectionSource?.Photo!=photo) StopInspection();
        if (busy || drag!=null || pan!=null)
        {
            StopInspection(false);
            FastPreview();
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
        var source=inspectionSource??=new(photo,capture?.Samples);
        requestedDetail=(map,rect,method,antiAlias);
        DetailStatus.Text="Refining…";
        DetailStatus.ToolTip="Rendering visible pixels from the original.";
        var colors=Canvas.Colors;
        inspection.Submit(token=>source.Read(map,rect,method,antiAlias,colors,token),frame=>
        {
            Canvas.Detail=frame;
            UpdateBaseline();
            RenderOptions.SetBitmapScalingMode(Canvas,BitmapScalingMode.NearestNeighbor);
            DetailStatus.Text="Full resolution";
            DetailStatus.ToolTip=$"Final sampling · {MethodPicker.SelectedItem} · Anti-aliasing {(antiAlias ? "on" : "off")}";
            Canvas.InvalidateVisual();
        },error=>
        {
            inspectionFailed=true;
            DetailStatus.Text="Preview only";
            DetailStatus.ToolTip=Guidance.Edit(error.GetBaseException())+" Preview retained. Click 100% to retry.";
        },delayMs:90);
    }
}
