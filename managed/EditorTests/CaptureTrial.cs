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

    public static void Run(int width,int height,string path,int depth)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        int bytes=depth/8;
        int length=checked(3*width*height*bytes);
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
            BitConverter.GetBytes(width*3*bytes).CopyTo(header,8);
            BitConverter.GetBytes(length).CopyTo(header,12);
            BitConverter.GetBytes(profileSize).CopyTo(header,16);
            digest.CopyTo(header,24);
            if (corrupt>=0) header[corrupt]^=1;
            return RgbCapture.Read(width,height,header,token,depth);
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
        Check(!window.Canvas.AllowDrop && !window.OpenPhoto.IsEnabled && !window.OpenSession.IsEnabled && !window.FullExport.IsEnabled &&
              !window.ApplyPreview.IsEnabled && !window.Draw.IsEnabled && !window.SaveSession.IsEnabled &&
              window.ReturnToHost.Visibility==Visibility.Visible,"Inspection-only controls");
        Check(!window.ViewShortcut(Key.P,ModifierKeys.Control) && !window.PanGesture(MouseButton.Left) &&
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
            Check(ReferenceEquals(window.InspectionPixels,capture.Samples) && frame.Original==frame.Corrected,
                "Inspection must reuse the capture");
            int stride=rect.Width*3;
            var actual=new byte[rect.Height*stride];
            var expected=new byte[actual.Length*bytes];
            frame.Corrected.CopyPixels(actual,stride,0);
            for (int y=0;y<rect.Height;y++)
            {
                file.Position=((rect.Y+y)*width+rect.X)*3*bytes;
                file.ReadExactly(expected.AsSpan(y*stride*bytes,stride*bytes));
            }
            byte[] rgb;
            if (depth==16)
            {
                var words=new ushort[actual.Length];
                for (int i=0;i<words.Length;i++) words[i]=RgbCapture.Expand(BitConverter.ToUInt16(expected,2*i));
                rgb=managed ? transform.Convert(words,false) : PhotoExport.ToRgb8(words,default);
            }
            else rgb=managed ? transform.Convert(expected,false) : expected;
            Check(actual.SequenceEqual(rgb),"ROI sample mismatch");
        }
        Inspect(true);
        Check(window.ColorButton.Parent==window.HeaderActions,"Inspection keeps ICC available");
        window.ColorButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Inspect(false);
        window.PanBy(new(113,-51));
        Inspect(false);
        window.ViewShortcut(Key.F,ModifierKeys.Control);
        window.ViewShortcut(Key.D1,ModifierKeys.Control);
        Inspect(false);
        window.ReturnToHost.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (width==1537) EditPreview(capture);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        if (capture.Samples is ushort[] high)
        {
            var raw=new byte[length];
            for (int i=0;i<high.Length;i++) BitConverter.TryWriteBytes(raw.AsSpan(2*i),RgbCapture.Pack(high[i]));
            hash.AppendData(raw);
        }
        else hash.AppendData(capture.Pixels);
        hash.AppendData(capture.Profile);
        Check(hash.GetHashAndReset().SequenceEqual(digest),"Original changed");
        Console.WriteLine($"PASS capture, ICC, identity, four inspection crops and source reuse. Test peak {Process.GetCurrentProcess().PeakWorkingSet64/1048576.0:F1} MiB");
    }

    private static void RenderFailures(RgbCapture capture,CurveWarp.Editing.Session state)
    {
        var photo=capture.Photo;
        using var output=MemoryMappedFile.CreateNew(null,capture.ByteCount);
        byte[] target=new byte[48];
        BitConverter.GetBytes(output.SafeMemoryMappedFileHandle.DangerousGetHandle().ToInt64()).CopyTo(target,16);
        int[] fields=[photo.Width,photo.Height,photo.Width*3*(photo.Depth/8),capture.ByteCount,1,photo.Depth*3];
        Buffer.BlockCopy(fields,0,target,24,24);
        byte[] Render(long memory,Action<int> progress,CancellationToken token=default) =>
            HostRender.Write(capture,state,target,CurveWarp.Imaging.Interpolation.Mitchell,true,memory,progress,token);

        try { Render(0,_=>{}); throw new Exception("Memory preflight bypassed"); }
        catch (IOException) {}
        target[36]^=1;
        try { Render(long.MaxValue,_=>{}); throw new Exception("Wrong output size accepted"); }
        catch (InvalidDataException) {}
        target[36]^=1;
        using var stop=new CancellationTokenSource();
        int last=0;
        try
        {
            Render(long.MaxValue,p=>{ last=p; stop.Cancel(); },stop.Token);
            throw new Exception("Partial render returned");
        }
        catch (OperationCanceledException) { Check(last is >0 and <100,"Must cancel mid-strip sequence"); }
        var packet=Render(PhotoExport.Available(),p=>last=p);
        using var stream=output.CreateViewStream(0,capture.ByteCount,MemoryMappedFileAccess.Read);
        Check(last==100 && packet[0]=='P' && target.AsSpan().SequenceEqual(packet.AsSpan(1,48)) &&
              SHA256.HashData(stream).AsSpan().SequenceEqual(packet.AsSpan(49)),"Render completion");
        stream.Position=0;
        byte[] actual=new byte[capture.ByteCount];
        stream.ReadExactly(actual);
        byte[] expected;
        if (capture.Samples is ushort[] words)
        {
            var rendered=CurveWarp.Imaging.FinalRenderer.Render(state.Map,words,
                method:CurveWarp.Imaging.Interpolation.Mitchell);
            expected=new byte[actual.Length];
            for (int i=0;i<rendered.Length;i++)
                BitConverter.TryWriteBytes(expected.AsSpan(2*i),RgbCapture.Pack(rendered[i]));
        }
        else expected=CurveWarp.Imaging.FinalRenderer.Render(state.Map,capture.Pixels,
            method:CurveWarp.Imaging.Interpolation.Mitchell);
        Check(expected.SequenceEqual(actual),"Strip boundaries differ from the full frame");
        Console.WriteLine("PASS low memory, bad target, partial cancellation, retry, digest and full-frame parity.");
    }

    private static void EditPreview(RgbCapture capture)
    {
        var window=new Editor(capture,edit:true);
        var panel=(FrameworkElement)window.Content;
        panel.Measure(new(1100,720));
        panel.Arrange(new(0,0,1100,720));
        var canvas=window.Canvas;
        void CheckBoundary()
        {
            Check(!window.Canvas.AllowDrop && window.HostApply.Visibility==Visibility.Visible && !window.HostApply.IsEnabled &&
                window.ReturnToHost.IsEnabled && window.ReturnToHost.Visibility==Visibility.Visible,
                "Preview must only return by cancellation");
            foreach (var b in new[]{window.OpenPhoto,window.OpenSession,window.SaveSession,
                window.ApplyPreview,window.FullExport,window.ClosePhoto})
                Check(!b.IsEnabled && window.FilePanel.Visibility==Visibility.Collapsed &&
                    window.FilePanel.IsAncestorOf(b),"Unexpected file command "+b.Content);
        }
        void Press(Button button)
        {
            Check(button.IsEnabled,"Disabled "+button.Content);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(window.Pending);
            Check(!canvas.Invalid,window.Status.Text);
            CheckBoundary();
        }
        void PressKey(Key key)
        {
            Check(window.HandleShortcut(key,0),"Handle "+key);
            Wait(window.Pending);
            Check(!canvas.Invalid,window.Status.Text);
            CheckBoundary();
        }
        CheckBoundary();
        Check(new[]{window.EditingTools,window.CurveTools,(Panel)window.SamplingTools}
            .All(p=>p.Visibility==Visibility.Visible) && !window.PanGesture(MouseButton.Left) &&
            window.PanGesture(MouseButton.Right),"Editing controls and pan gestures");
        var original=canvas.Preview;
        // This offscreen window loads the photo before layout. Fit the arranged
        // canvas before testing clicks against screen-sized anchor squares.
        Press(window.FitButton);
        Check(canvas.View.Scale>.1 && !window.ZoomSelection.IsEnabled,"captured photo without curves");
        Press(window.Draw);
        window.AddAnchor(new(150,500));
        window.DrawClick(new(1350,540),1,ModifierKeys.Shift);
        Check(canvas.Draft!.Parts[0].D.Y==500,"Shift constrains captured trace");
        Check(window.ZoomSelection.IsEnabled,"zoom is available for a draft segment");
        window.AddAnchor(new(1400,550));
        Check(window.HandleShortcut(Key.Back,0) && canvas.Draft!.Parts[^1].D.X==1350,
            "Backspace restores previous endpoint");
        window.DrawClick(new(1351,500),2);
        Wait(window.Pending);
        Check(canvas.State!.Features.Single().Path.Parts.Length==1,"automatic captured line");
        Press(window.Undo);
        Check(window.BindDraft.IsEnabled && canvas.Draft!.Parts.Length==1,"Double-click finishes captured trace");
        var endpoint=canvas.View.Screen(new(150,500));
        var endpointItems=window.AnchorMenu(endpoint)!.Items.OfType<MenuItem>();
        Check(!endpointItems.Any(i=>Equals(i.Header,"Remove anchor")),"Two-point trace omits removal");
        window.UpdatePointer(endpoint);
        Check(window.HandleShortcut(Key.Delete,0) && canvas.Draft!.Parts.Length==1,"Keep two anchors");
        var resume=endpointItems.Single(i=>Equals(i.Header,"Continue drawing"));
        resume.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        window.AddAnchor(new(100,450));
        Check(canvas.Draft!.Parts.Length==2 && canvas.Draft.Parts[0].D.X==150,"Extend captured trace");
        PressKey(Key.Escape);
        Check(canvas.Draft!.Parts.Length==1 && window.BindDraft.IsEnabled,"Restore captured trace");
        Press(window.BindDraft);
        var boundMenu=window.AnchorMenu(canvas.View.Screen(new(150,500)));
        Check(boundMenu!=null && !boundMenu.Items.OfType<MenuItem>().Any(i=>Equals(i.Header,"Continue drawing")),
            "Bound endpoint cannot extend");
        Check(canvas.Preview==original && canvas.State!.Map.Identity,"Binding changed the photo");
        var middle=canvas.View.Screen(new(750,500));
        Check(window.BeginDrag(middle),"Grab captured target");
        window.UpdateDrag(middle+new CurveWarp.Geometry.Point(0,8)*canvas.View.Scale,0);
        window.EndDrag();
        Wait(window.Pending);
        var moved=canvas.State!;
        Check(!canvas.Invalid && !moved.Pixels.SequenceEqual(capture.Photo.Original),"Missing correction");
        Press(window.Undo);
        Check(canvas.State!.Map.Identity,"Undo capture edit");
        Press(window.Redo);
        Check(canvas.State!.Pixels.SequenceEqual(moved.Pixels),"Redo capture edit");
        Press(window.GridButton);
        Check(canvas.ShowGrid && window.ViewShortcut(Key.B,ModifierKeys.Control) && canvas.Compare &&
              window.ReleaseComparison(Key.B),"Grid and original comparison");
        window.MethodPicker.SelectedIndex=1;
        window.AntiAlias.IsChecked=false;
        Press(window.ActualButton);
        Wait(window.ColorsPending);
        Wait(window.InspectionPending);
        Check(ReferenceEquals(window.InspectionPixels,capture.Samples) &&
              canvas.Detail is { Baseline:not null } detail && detail.Corrected!=detail.Original,
              "Edited inspection must use the original capture");
        RenderFailures(capture,moved);
        Check(window.ResetAll.IsEnabled,"Reset all menu available");
        window.ResetAll.RaiseEvent(new System.Windows.RoutedEventArgs(MenuItem.ClickEvent));
        Wait(window.Pending);
        Check(canvas.State!.Map.Identity && window.ViewShortcut(Key.P,ModifierKeys.Control),"Reset and draw");
        window.AddAnchor(new(150,700));
        Press(window.DrawProtection);
        window.AddAnchor(new(1350,700));
        PressKey(Key.Enter);
        Check(canvas.State!.Features.Single().Protected,"Captured protection");
        var protectMenu=window.AnchorMenu(canvas.View.Screen(new(1350,700)))!;
        protectMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"Continue drawing"))
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        window.AddAnchor(new(1400,700));
        PressKey(Key.Enter);
        Check(canvas.State!.Features.Single() is { Protected:true,Path.Parts.Length:2 },
            "Extend freshly protected trace without changing its role");
        Press(WorkspaceTrial.CurveLock(window,0));
        var unboundMenu=window.AnchorMenu(canvas.View.Screen(new(150,700)))!;
        Check(unboundMenu.Items.OfType<MenuItem>().Any(i=>Equals(i.Header,"Remove anchor") && i.IsEnabled),
            "Unbound three-point trace offers endpoint removal");
        window.UpdatePointer(canvas.View.Screen(new(150,700)));
        Check(window.HandleShortcut(Key.Delete,0),"Delete unbound endpoint");
        Wait(window.Pending);
        Check(canvas.State!.Features.Single().Path.Parts[0].A.X==1350,"Trim hovered endpoint");
        Press(window.Undo);
        unboundMenu=window.AnchorMenu(canvas.View.Screen(new(150,700)))!;
        unboundMenu.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"Continue drawing"))
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        window.AddAnchor(new(100,700));
        window.UpdatePointer(canvas.View.Screen(new(100,700)));
        Check(canvas.Cursor==CanvasCursors.Finish,"protected endpoint finish cursor");
        Check(window.HandleShortcut(Key.Back,ModifierKeys.Shift) && canvas.Draft!.Parts[0].A.X==150,
            "Backspace while extending protection with Shift held");
        window.AddAnchor(new(100,700));
        window.DrawClick(new(100,700),1);
        Wait(window.Pending);
        Check(canvas.State!.Features.Single() is { Protected:true,Path.Parts.Length:3 } &&
            !window.Directions.IsEnabled,"Click the last prepended point to finish a protected trace");
        foreach (var y in new[]{200,430})
        {
            Press(window.Draw);
            window.AddAnchor(new(150,y));
            int count=canvas.State!.Features.Length;
            Check(window.List.Items.Count==count && window.DrawingRow.Visibility==Visibility.Visible &&
                window.CurveScroll.IsEnabled && !window.List.IsEnabled,"Show captured curves while drawing");
            window.AddAnchor(new(1350,y));
            PressKey(Key.Enter);
            Check(window.List.Items.Count==count+1 && window.DrawingRow.Visibility==Visibility.Collapsed,
                "Finished curve replaces temporary row");
        }
        WorkspaceTrial.Layout(window,true);
        var lockedImage=canvas.Preview;
        var box=WorkspaceTrial.EditName(window,0);
        box.Text="Roof";
        Check(window.HandleShortcut(Key.Enter,0) && canvas.State!.Features[0].Name=="Roof" &&
            canvas.Preview==lockedImage,"Rename protected curve in Photoshop");
        window.List.SelectedIndex=2;
        Press(WorkspaceTrial.CurveLock(window,0));
        Check(canvas.State!.Features[0].Unbound && canvas.Selected==2,
            "Unbind captured protection by row");
        lockedImage=canvas.Preview;
        Press(WorkspaceTrial.CurveLock(window,0));
        Check(!canvas.State!.Features[0].Unbound && !canvas.State.Features[0].Protected &&
            canvas.Preview==lockedImage,"Bind captured curve without a jump");
        Press(WorkspaceTrial.CurveLock(window,0));
        Check(canvas.State!.Features[0].Protected && canvas.Selected==2 && canvas.Preview==lockedImage,
            "Relock captured curve by row");
        Press(WorkspaceTrial.Eye(window,0));
        var selectedId=canvas.State!.Features[2].Id;
        window.ConfirmDeletion=prompt=>prompt.Contains("Roof") && prompt.Contains("(hidden, protected)");
        Press(WorkspaceTrial.Bin(window,0));
        Check(canvas.State!.Features.Length==2 && canvas.Selected==1 && canvas.State.Features[1].Id==selectedId,
            "Delete hidden protection without changing selected curve");
        Press(window.Undo);
        Check(canvas.Selected==2 && canvas.State!.Features[0] is { Visible:false,Protected:true },
            "Undo row deletion restores visibility and selection");
        window.ConfirmDeletion=null;
        bool closed=false;
        window.Closed+=(_,_)=>closed=true;
        window.ReturnToHost.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(closed,"Return to Photoshop");
        var interrupted=new Editor(capture,edit:true);
        interrupted.ViewShortcut(Key.P,ModifierKeys.Control);
        interrupted.AddAnchor(new(100,100));
        var decision=interrupted.MayLeave();
        Check(!decision.IsCompleted && interrupted.LeaveSave.Visibility==Visibility.Collapsed,
            "Photoshop close decision");
        interrupted.CloseWithoutSaving();
        Wait(decision);
        Check(!decision.Result && interrupted.CompletedOutput==null,"Host cancellation during decision");
        Console.WriteLine("PASS Photoshop preview editing, history, inspection, protection and disabled output.");
    }
}
