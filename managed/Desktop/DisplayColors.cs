using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CurveWarp.Editing;

namespace CurveWarp.Desktop;

public partial class Editor
{
    private readonly PreviewQueue<DisplayTransform> colors=new();
    private string? monitor;
    private byte[]? appliedProfile;
    private bool manageColors=true;
    internal Task ColorsPending => colors.Drain;

    private void InitializeColors()
    {
        SourceInitialized+=(_,_)=>CheckMonitor(true);
        Activated+=(_,_)=>CheckMonitor(true);
        LocationChanged+=(_,_)=>CheckMonitor();
        SizeChanged+=(_,_)=>CheckMonitor();
        Closed+=(_,_)=>colors.Cancel();
        ColorButton.Click+=(_,_)=>{
            manageColors=!manageColors;
            CheckMonitor(true);
        };
    }

    private void CheckMonitor(bool force=false)
    {
        if (State==null || !manageColors)
        {
            ResetColors();
            return;
        }
        var hwnd=new WindowInteropHelper(this).Handle;
        if (hwnd==IntPtr.Zero) return;
        string device=MonitorProfile.Device(hwnd);
        if (!force && monitor==device) return;
        monitor=device;
        PrepareColors(()=>MonitorProfile.Read(device));
    }

    private void ResetColors()
    {
        monitor=null;
        appliedProfile=null;
        colors.Cancel();
        ColorButton.IsEnabled=State!=null;
        ColorButton.Content=manageColors ? "ICC on" : "ICC off";
        ColorButton.Foreground=Brushes.White;
        ColorButton.ToolTip=manageColors ? "Use the embedded and monitor profiles for display."
            : "Unmanaged display. Click to apply ICC profiles.";
        SetColors(null);
    }

    internal void PrepareColors(Func<byte[]> readMonitor)
    {
        var photo=State!.Photo;
        var original=Canvas.Original!;
        var preview=Canvas.Preview!;
        ColorButton.IsEnabled=true;
        var previous=Canvas.Colors;
        var previousProfile=appliedProfile;
        byte[]? profile=null;
        ColorButton.Content="ICC…";
        ColorButton.ToolTip="Preparing display colors…";
        colors.Submit(token=>{
            string? warning=null;
            try { profile=readMonitor(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                warning="Using sRGB for the monitor. "+e.Message;
            }
            token.ThrowIfCancellationRequested();
            if (previous!=null && profile!=null && previousProfile!=null && profile.AsSpan().SequenceEqual(previousProfile))
                return previous;
            var transform=DisplayTransform.Create(photo,profile,warning,capture?.Profile);
            transform.Preview(original,token);
            transform.Preview(preview,token);
            return transform;
        },transform=>{
            appliedProfile=profile;
            ColorButton.Content=transform.Warning==null ? "ICC on" : "ICC !";
            ColorButton.Foreground=transform.Warning==null ? Brushes.LightGreen : Brushes.Gold;
            ColorButton.ToolTip=transform.Description+"\n"+(transform.Warning==null ? "" : transform.Warning+"\n")+
                "Click for unmanaged display. Exports keep their original color space.";
            SetColors(transform);
        },error=>{
            ColorButton.Content="ICC !";
            ColorButton.Foreground=Brushes.Gold;
            ColorButton.ToolTip="Unmanaged display. "+error.GetBaseException().Message;
            SetColors(null);
        });
    }

    private void SetColors(DisplayTransform? transform)
    {
        if (Canvas.Colors==transform) return;
        Canvas.Colors=transform;
        StopInspection(false);
        UpdateInspection();
        Canvas.InvalidateVisual();
    }

    // Prime display copies while the edit worker owns the new preview. Raw
    // frames remain valid across monitor changes, undo and cancelled drags.
    private BitmapSource PreviewBitmap(Session state,CancellationToken token)
    {
        var image=PhotoFile.Bitmap(state.Photo,state.Pixels);
        Canvas.Colors?.Preview(image,token);
        return image;
    }
}
