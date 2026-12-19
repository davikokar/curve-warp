using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using CurveWarp.Desktop;

internal static class CaptureTrial
{
    private static void Check(bool ok,string test)
    {
        if (!ok) throw new Exception(test);
    }

    private static void Wait(Task task)
    {
        var frame=new DispatcherFrame();
        var dispatcher=Dispatcher.CurrentDispatcher;
        task.ContinueWith(_=>dispatcher.BeginInvoke(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    public static void Run(int width,int height,string path)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        int length=checked(3*width*height);
        using var file=File.OpenRead(path);
        int profileSize=checked((int)file.Length-length);
        var digest=SHA256.HashData(file);
        RgbCapture Read(int corrupt=-1,CancellationToken token=default)
        {
            // The test file stands in for the read-only page-file mapping supplied by the plug-in.
            using var source=MemoryMappedFile.CreateFromFile(path,FileMode.Open,null,0,MemoryMappedFileAccess.Read);
            var header=new byte[56];
            var handle=source.SafeMemoryMappedFileHandle;
            BitConverter.GetBytes(handle.DangerousGetHandle().ToInt64()).CopyTo(header,0);
            handle.SetHandleAsInvalid(); // Read takes sole ownership.
            BitConverter.GetBytes(width*3).CopyTo(header,8);
            BitConverter.GetBytes(length).CopyTo(header,12);
            BitConverter.GetBytes(profileSize).CopyTo(header,16);
            digest.CopyTo(header,24);
            if (corrupt>=0) header[corrupt]^=1;
            return RgbCapture.Read(width,height,header,token);
        }
        if (width<2000)
        {
            foreach (int pos in new[]{8,12,19,20,24,55})
            {
                try { Read(pos); throw new Exception("Invalid descriptor accepted"); }
                catch (InvalidDataException) {}
            }
            try { Read(token:new CancellationToken(true)); throw new Exception("Ignored cancellation"); }
            catch (OperationCanceledException) {}
        }

        var clock=Stopwatch.StartNew();
        var capture=Read();
        var photo=capture.Photo;
        Console.WriteLine($"Capture and preview {clock.ElapsedMilliseconds} ms, {photo.RasterWidth} x {photo.RasterHeight}");
        file.Position=length;
        var profile=new byte[profileSize];
        file.ReadExactly(profile);
        Check(profile.SequenceEqual(capture.Profile) && photo.EncodedOriginal.IsDefaultOrEmpty,"Source metadata");
        File.WriteAllBytes(path+".preview",photo.Original);
        var window=new Editor(capture);
        var panel=(FrameworkElement)window.Content;
        panel.Measure(new(1100,720));
        panel.Arrange(new(0,0,1100,720));
        Check(!window.OpenPhoto.IsEnabled && !window.OpenSession.IsEnabled && !window.FullExport.IsEnabled &&
              !window.ApplyPreview.IsEnabled && !window.Draw.IsEnabled && !window.SaveSession.IsEnabled &&
              window.ReturnToHost.Visibility==Visibility.Visible,"Inspection-only controls");
        Check(!window.ViewShortcut(Key.P,ModifierKeys.Control) && window.PanGesture(MouseButton.Left) &&
              window.PanGesture(MouseButton.Right),"Inspection-only shortcuts");
        window.PrepareColors(()=>profileSize==0 ? throw new IOException("Test monitor fallback") : profile);
        Wait(window.ColorsPending);
        var transform=window.Canvas.Colors ?? throw new Exception("Missing document transform");
        Check(transform.SourceName.Contains("Untagged")==(profileSize==0),"Source profile mismatch");
        Check(window.ViewShortcut(Key.D1,ModifierKeys.Control),"Actual size");
        void Inspect(bool managed)
        {
            Wait(window.InspectionPending);
            var frame=window.Canvas.Detail ?? throw new Exception("Missing detail "+window.DetailStatus.ToolTip);
            var rect=frame.Bounds;
            Check(ReferenceEquals(window.InspectionPixels,capture.Pixels) && frame.Original==frame.Corrected,
                "Inspection must reuse the capture");
            int stride=rect.Width*3;
            var actual=new byte[rect.Height*stride];
            var expected=new byte[actual.Length];
            frame.Corrected.CopyPixels(actual,stride,0);
            for (int y=0;y<rect.Height;y++)
            {
                file.Position=((rect.Y+y)*width+rect.X)*3;
                file.ReadExactly(expected.AsSpan(y*stride,stride));
            }
            Check(actual.SequenceEqual(managed ? transform.Convert(expected,false) : expected),"ROI sample mismatch");
        }
        Inspect(true);
        window.ColorButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Inspect(false);
        window.PanBy(new(113,-51));
        Inspect(false);
        window.ViewShortcut(Key.F,ModifierKeys.Control);
        window.ViewShortcut(Key.D1,ModifierKeys.Control);
        Inspect(false);
        window.ReturnToHost.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(capture.Pixels);
        hash.AppendData(capture.Profile);
        Check(hash.GetHashAndReset().SequenceEqual(digest),"Original changed");
        Console.WriteLine($"PASS capture, ICC, identity, four inspection crops and source reuse. Test peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
    }
}
