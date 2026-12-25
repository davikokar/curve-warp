using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CurveWarp.Desktop;
using P=CurveWarp.Geometry.Point;

internal static class ZoomTrial
{
    internal static async Task Run(Editor window)
    {
        var canvas=window.Canvas;
        var state=canvas.State!;
        var photo=state.Photo;
        double dpi=VisualTreeHelper.GetDpi(canvas).DpiScaleX;
        var size=new P(canvas.ActualWidth,canvas.ActualHeight);
        var center=size*.5;
        var image=new P(photo.Width,photo.Height);
        void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        await window.ColorsPending;
        foreach (var (shortcut,position) in new[]{(false,0d),(true,1d),(false,.5),(true,.5)})
        {
            window.ViewShortcut(Key.F,ModifierKeys.Control);
            window.ZoomTo(center,(shortcut ? 3 : 2)/dpi);
            // Inspect corners and an interior point, then return to actual pixels.
            var focus=image*position;
            if (position==.5 && image.X>size.X*dpi+100) focus+=new P(30,0);
            window.PanBy(center-canvas.View.Screen(focus));
            await window.InspectionPending;
            Check(canvas.Detail!=null,"Missing magnified crop");
            if (shortcut) Check(window.ViewShortcut(Key.D1,ModifierKeys.Control),"Ctrl+1");
            else window.ActualButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await window.InspectionPending;
            var view=canvas.View;
            var rect=canvas.Detail?.Bounds ?? throw new InvalidOperationException("Missing actual crop");
            Console.WriteLine($"RGB{photo.Depth} {image.X}x{image.Y} shortcut={shortcut} scale={view.Scale*dpi:F3} "+
                $"canvas={size.X*dpi:F1}x{size.Y*dpi:F1} crop={rect} origin={view.Origin.X:F1},{view.Origin.Y:F1}");
            Check(Math.Abs(view.Scale*dpi-1)<1e-9 && canvas.State==state,"Actual scale or edits changed");
            Check(rect.Width>=Math.Min(photo.Width,Math.Floor(size.X*dpi)) &&
                rect.Height>=Math.Min(photo.Height,Math.Floor(size.Y*dpi)),"Actual pixels left avoidable blank space");
            void Axis(double origin,double extent,double pixels,double point)
            {
                double gap=extent*dpi-pixels;
                double expected=gap>=0 ? gap*.5 : position==0 ? 0 :
                    position==1 ? gap : extent*dpi*.5-point;
                Check(Math.Abs(origin*dpi-expected)<=.500001,"Unexpected actual pixel focus");
            }
            Axis(view.Origin.X,size.X,image.X,focus.X);
            Axis(view.Origin.Y,size.Y,image.Y,focus.Y);
            Check(window.ViewShortcut(Key.D1,ModifierKeys.Control) && canvas.View==view,"Repeated 100% drift");
        }
        window.ViewShortcut(Key.F,ModifierKeys.Control);
    }
}
