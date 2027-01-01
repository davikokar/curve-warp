using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using CurveWarp.Desktop;
using CurveWarp.Editing;
using CurveWarp.Geometry;

static class WorkspaceTrial
{
    private static void Require(bool ok,string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    private static void Click(Button button)
    {
        Require(button.IsEnabled,"Disabled "+button.Name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    internal static Button Eye(Editor editor,int index) => RowButton(editor,index,"Eye");
    internal static Button CurveLock(Editor editor,int index) => RowButton(editor,index,"CurveLock");

    internal static Button Bin(Editor editor,int index) => RowButton(editor,index,"CurveBin");

    private static Button RowButton(Editor editor,int index,string name)
    {
        ((FrameworkElement)editor.Content).UpdateLayout();
        var row=(ListBoxItem)editor.List.Items[index];
        row.ApplyTemplate();
        return (Button)row.Template.FindName(name,row);
    }

    internal static TextBox EditName(Editor editor,int index)
    {
        ((FrameworkElement)editor.Content).UpdateLayout();
        var row=(ListBoxItem)editor.List.Items[index];
        row.ApplyTemplate();
        editor.BeginRename(row);
        var box=(TextBox)row.Template.FindName("CurveName",row);
        Require(box.Visibility==Visibility.Visible && box.SelectedText==box.Text &&
            editor.Canvas.Selected==index,"Select curve name for editing");
        return box;
    }

    public static void Layout(Editor editor,bool host)
    {
        var root=(FrameworkElement)editor.Content;
        Require(editor.List.Items.Count==3,"Expected three curves");
        foreach (var button in new[]{editor.Draw,editor.DrawProtection,editor.SelectTool})
            Require(button.Content is Canvas && button.ToolTip is string { Length:>0 } &&
                System.Windows.Automation.AutomationProperties.GetName(button).Length>0,"Drawing icon "+button.Name);
        var files=new[]{editor.OpenPhoto,editor.OpenSession,editor.SaveSession,editor.ClosePhoto,
            editor.ApplyPreview,editor.FullExport,editor.FileAbout};
        Require(editor.FilePanel.Visibility==(host ? Visibility.Collapsed : Visibility.Visible) &&
            editor.FileCommands.Children.Cast<Button>().SequenceEqual(files) &&
            files.All(b=>b.Content is string { Length:>0 }),"Desktop File panel text commands");
        Require(editor.HostActions.Children.Cast<Button>().SequenceEqual(new[]{editor.ReturnToHost,editor.HostApply,editor.HostAbout}) &&
            editor.HostAbout.Visibility==(host ? Visibility.Visible : Visibility.Collapsed),"Photoshop action order");
        var about=new AboutWindow(host);
        Require(about.Product.Text==(host ? "Curve Warp for Photoshop" : "Curve Warp Desktop") &&
            about.Release.Text.StartsWith("Version ") && long.TryParse(about.Release.Text.Split(' ').Last(),out var build) &&
            build>0 && about.Release.Text.Contains("Build "),"Product and build number in About");
        about.Close();
        var views=new[]{editor.Sources,editor.GridButton,editor.Overlays,editor.OriginalButton};
        Require(editor.ViewTools.Children.Count==4 && views.All(b=>b.Parent==editor.ViewTools &&
            b.Content is Canvas && b.ToolTip is string { Length:>0 } &&
            System.Windows.Automation.AutomationProperties.GetName(b).Length>0),"View icons and tooltips");
        var zooms=new[]{editor.FitButton,editor.ActualButton,editor.ZoomSelection};
        Require(editor.ZoomTools.Children.Count==3 && zooms.All(b=>b.Parent==editor.ZoomTools &&
            b.Content is Canvas && b.ToolTip is string { Length:>0 } &&
            System.Windows.Automation.AutomationProperties.GetName(b).Length>0),"Zoom icons and tooltips");
        var edits=new[]{editor.Undo,editor.Redo};
        Require(editor.EditTools.Children.Count==2 && edits.All(b=>b.Parent==editor.EditTools &&
            b.Content is Canvas && ToolTipService.GetShowOnDisabled(b) &&
            System.Windows.Automation.AutomationProperties.GetName(b)==b.Name) &&
            editor.Undo.ToolTip.ToString()!.Contains("Ctrl+Z") && editor.Redo.ToolTip.ToString()!.Contains("Ctrl+Y"),
            "Edit icons and history shortcuts");
        int selected=editor.List.SelectedIndex;
        var original=editor.Canvas.State!;
        Require(selected>=0 && editor.InfluenceControls.IsEnabled,"Editable selection");
        foreach (var text in new[]{"99","invalid",""})
        {
            editor.Radius.Text=text;
            editor.List.SelectedIndex=(selected+1)%3;
            Require(editor.List.SelectedIndex==selected && editor.Canvas.Selected==selected &&
                editor.Radius.Text==text && !editor.Draw.IsEnabled && !editor.ResetAll.IsEnabled &&
                !editor.BindDraft.IsEnabled &&
                !editor.List.IsEnabled && !editor.Directions.IsEnabled && editor.InfluenceControls.IsEnabled &&
                !editor.HostApply.IsEnabled && !editor.FullExport.IsEnabled && !editor.SaveSession.IsEnabled &&
                !editor.HandleShortcut(Key.P,0) && !editor.BeginDrag(editor.Canvas.View.Screen(original.Features[selected].Path.Parts[0].A)),
                "Lost pending radius or accepted another edit");
            Require(editor.HandleShortcut(Key.Escape,0) && editor.Canvas.State==original &&
                editor.Radius.Text=="Full" && editor.List.IsEnabled,"Revert pending radius");
        }
        Console.WriteLine($"PASS pending radius preserved across selection and editing attempts host={host}");
        foreach (var (width,height) in new[]{(1160,790),(870,630),(854,591),(1160,790)})
        {
            void Arrange()
            {
                root.Measure(new(width,height));
                root.Arrange(new(0,0,width,height));
                root.UpdateLayout();
            }
            foreach (var view in new[]{editor.FitButton,editor.ActualButton})
            {
                Click(view);
                Arrange();
                for (int i=0;i<original.Features.Length;i++)
                {
                    var feature=original.Features[i];
                    var part=feature.Path.Parts[0];
                    editor.UpdatePointer(editor.Canvas.View.Screen(part.At(.5)));
                    Require(editor.Canvas.Hovered==i && Equals(((ListBoxItem)editor.List.Items[i]).Tag,"Hover"),
                        "Canvas hover highlights matching curve row");
                    Require(editor.Canvas.Cursor==(feature.Protected ? CanvasCursors.Locked : Cursors.SizeAll),
                        "Only editable lines advertise dragging");
                    editor.UpdatePointer(editor.Canvas.View.Screen(part.A));
                    Require(editor.Canvas.Cursor==(feature.Protected ? CanvasCursors.Locked : CanvasCursors.MoveAnchor),
                        "Endpoint movement cursor");
                    if (feature.Protected)
                    {
                        editor.UpdatePointer(editor.Canvas.View.Screen(part.At(.5)),ModifierKeys.Control);
                        Require(editor.Canvas.Cursor==CanvasCursors.Locked,"Ctrl cannot move a protected line");
                    }
                }
                Require(editor.Canvas.Selected==selected && editor.Canvas.State==original,"Hover changed selection or geometry");
                var arm=editor.Canvas.View.Screen(original.Features[selected].Path.Parts[0].B);
                editor.UpdatePointer(arm);
                Require(editor.Canvas.Cursor==CanvasCursors.MoveHandle,"Round handle movement cursor");
                editor.UpdatePointer(arm,ModifierKeys.Control);
                Require(editor.Canvas.Cursor==Cursors.SizeAll,"Ctrl movement cursor");
                editor.UpdatePointer(null);
                Require(editor.Canvas.Cursor==Cursors.Arrow && editor.Canvas.Hovered==-1,"Leave clears hover");
                double before=editor.Canvas.ActualHeight;
                var metadata=editor.Metadata.Text;
                editor.Metadata.Text="RGB8 "+new string('x',500)+".png";
                editor.Status.Text="Write failed · "+new string('x',500)+".png";
                Arrange();
                Require(editor.Status.ToolTip as string==editor.Status.Text &&
                    editor.Canvas.ActualHeight==before,"Long status resized workspace or lost text");
                var info=editor.Metadata.TranslatePoint(new(),root);
                Require(editor.Footer.IsAncestorOf(editor.Metadata) && editor.Metadata.TextAlignment==TextAlignment.Right &&
                    info.Y>=editor.Canvas.TranslatePoint(new(),root).Y+editor.Canvas.ActualHeight &&
                    info.X+editor.Metadata.ActualWidth<=width && info.Y+editor.Metadata.ActualHeight<=height &&
                    editor.Metadata.ToolTip as string==editor.Metadata.Text,"Photo details at bottom right");
                editor.Metadata.Text=metadata;
                Require(editor.CurveScroll.ActualHeight>=96 && editor.Canvas.ActualWidth>200,"Lost list or canvas");
                var curves=editor.CurvesPanel;
                double bottom=editor.CurveScroll.TranslatePoint(new(),curves).Y+editor.CurveScroll.ActualHeight;
                double radiusTop=editor.InfluenceControls.TranslatePoint(new(),curves).Y;
                Require(curves.IsAncestorOf(editor.List) && curves.IsAncestorOf(editor.Radius) &&
                    radiusTop>=bottom && radiusTop+editor.InfluenceControls.ActualHeight<=curves.ActualHeight &&
                    editor.Radius.ActualWidth>60,"Selected radius below the curve list");
                for (int i=0;i<3;i++)
                {
                    var item=(ListBoxItem)editor.List.ItemContainerGenerator.ContainerFromIndex(i);
                    Require(item!=null && item.TranslatePoint(new(),editor.CurveScroll).Y+item.ActualHeight<=editor.CurveScroll.ActualHeight,
                        "Clipped curve row "+i);
                    var bin=Bin(editor,i);
                    double right=bin.TranslatePoint(new(),item!).X+bin.ActualWidth;
                    Require(bin.Content is Canvas && bin.ToolTip!=null && right<=item!.ActualWidth &&
                        right>=item.ActualWidth-12 && editor.DraftRow.Visibility==Visibility.Collapsed,
                        "Bin at right edge of curve row "+i);
                    HoverRow(item!,true);
                    Require(editor.Canvas.Hovered==i && Equals(item!.Tag,"Hover") &&
                        editor.List.SelectedIndex==selected && editor.Canvas.Selected==selected &&
                        editor.Canvas.State==original,"Row hover locates curve without selection");
                    HoverRow(item!,false);
                    Require(editor.Canvas.Hovered==-1 && item!.Tag==null,"Row leave clears both highlights");
                }
                Require(views.All(b=>b.ActualWidth>=28 && b.ActualHeight>=28 &&
                    b.TranslatePoint(new(),root).Y>=editor.Draw.TranslatePoint(new(),root).Y+editor.Draw.ActualHeight &&
                    b.TranslatePoint(new(),root).Y+b.ActualHeight<=editor.FitButton.TranslatePoint(new(),root).Y),
                    "View panel between Drawing and Zoom");
                Require(editor.ZoomHeader.Parent==editor.ZoomPanel && editor.Zoom.Parent==editor.ZoomHeader &&
                    editor.ZoomHeader.ActualWidth>=editor.ZoomHeader.DesiredSize.Width &&
                    editor.ZoomHeader.ActualHeight>0 && editor.Zoom.Text.Length>0,
                    "Visible zoom percentage in panel header");
                Require(zooms.All(b=>b.ActualWidth>=28 && b.ActualHeight>=28 &&
                    b.TranslatePoint(new(),root).Y>=editor.Sources.TranslatePoint(new(),root).Y+editor.Sources.ActualHeight &&
                    b.TranslatePoint(new(),root).Y+b.ActualHeight<=editor.Undo.TranslatePoint(new(),root).Y),
                    "Zoom panel below View");
                Require(edits.All(b=>b.ActualWidth>=28 && b.ActualHeight>=28 &&
                    b.TranslatePoint(new(),root).Y>=editor.ZoomSelection.TranslatePoint(new(),root).Y+editor.ZoomSelection.ActualHeight &&
                    b.TranslatePoint(new(),root).Y+b.ActualHeight<=(host ? (FrameworkElement)editor.ReturnToHost : editor.Footer).TranslatePoint(new(),root).Y),
                    "Edit panel below Zoom");
                if (!host)
                {
                    Require(editor.FilePanel.TranslatePoint(new(),root).Y+editor.FilePanel.ActualHeight<=
                        editor.Draw.TranslatePoint(new(),root).Y,"File above Drawing");
                    foreach (var button in files)
                    {
                        var position=button.TranslatePoint(new(),root);
                        var label=new TextBlock { Text=(string)button.Content,FontSize=button.FontSize,FontFamily=button.FontFamily };
                        label.Measure(new(double.PositiveInfinity,double.PositiveInfinity));
                        Require(button.ActualHeight>=24 && position.Y+button.ActualHeight<=height+.1 &&
                            button.ActualWidth>=label.DesiredSize.Width+button.Padding.Left+button.Padding.Right,
                            "Clipped File command "+button.Name);
                    }
                }
                Require(editor.CancelOperation.Visibility==Visibility.Collapsed,"No idle cancellation button");
                foreach (var b in new[]{editor.Draw,editor.DrawProtection,editor.SelectTool,editor.Undo,editor.Redo,editor.Baseline,
                    host ? editor.HostApply : editor.FullExport,host ? editor.ReturnToHost : editor.ClosePhoto,host ? editor.HostAbout : editor.FileAbout})
                {
                    var p=b.TranslatePoint(new(),root);
                    Require(b.ActualHeight>=24 && p.X>=0 && p.Y>=0 && p.X+b.ActualWidth<=width+.1 &&
                        p.Y+b.ActualHeight<=height+.1,"Clipped "+b.Name);
                }
                Require(editor.ColorButton.Parent==editor.ViewHeader && editor.ColorButton.ActualHeight>=24 &&
                    editor.ViewHeader.TranslatePoint(new(),root).Y+editor.ViewHeader.ActualHeight<=
                    editor.ViewTools.TranslatePoint(new(),root).Y,"ICC in View header");
                var straighten=editor.StraightenPanel;
                var quality=editor.QualityPanel;
                Require(quality.TranslatePoint(new(),root).Y>=straighten.TranslatePoint(new(),root).Y+straighten.ActualHeight &&
                    quality.IsAncestorOf(editor.AntiAlias) && quality.IsAncestorOf(editor.MethodPicker) &&
                    quality.IsAncestorOf(editor.Baseline) && editor.MethodPicker.ActualWidth>=163 &&
                    editor.Canvas.TranslatePoint(new(),root).Y+editor.Canvas.ActualHeight>=
                    editor.Baseline.TranslatePoint(new(),root).Y+editor.Baseline.ActualHeight,
                    "Image Quality below Straighten and full-height canvas");
                var help=editor.HelpButton;
                var helpPosition=help.TranslatePoint(new(),root);
                Require(helpPosition.X==quality.TranslatePoint(new(),root).X && help.ActualHeight>=24 &&
                    helpPosition.Y>=quality.TranslatePoint(new(),root).Y+quality.ActualHeight &&
                    helpPosition.Y+help.ActualHeight<=editor.Footer.TranslatePoint(new(),root).Y,
                    "Shortcuts below Image Quality");
                Require(straighten.TranslatePoint(new(),root).Y>=curves.TranslatePoint(new(),root).Y+curves.ActualHeight,
                    "Straighten panel below Curves");
                foreach (var b in new[]{editor.BestFitButton,editor.HorizontalButton,editor.VerticalButton,editor.TwoPoints})
                {
                    var p=b.TranslatePoint(new(),root);
                    Require(straighten.IsAncestorOf(b) && b.Content is Canvas && b.ToolTip is string { Length:>0 } &&
                        System.Windows.Automation.AutomationProperties.GetName(b).Length>0 &&
                        b.ActualWidth>=28 && b.ActualHeight>=28 && p.X+b.ActualWidth<=width+.1 &&
                        p.Y+b.ActualHeight<=height+.1,"Straighten icon "+b.Name);
                }
            }
            Click(editor.HelpButton);
            Require(editor.HelpPanel.Visibility==Visibility.Visible && editor.HandleShortcut(Key.F1,0) &&
                editor.HelpPanel.Visibility==Visibility.Collapsed,"Open Shortcuts by button and close with F1");
            Require(editor.HandleShortcut(Key.F1,0),"F1");
            Arrange();
            Require(!editor.Workspace.IsEnabled && editor.HelpPanel.Visibility==Visibility.Visible &&
                editor.CloseHelp.ActualWidth>0,"Shortcut panel");
            var hints=editor.HelpRows.Items.Cast<object>().Select(item=>item.ToString()!).ToArray();
            Require(hints.Any(h=>h.Contains("Backspace")) && !hints.Any(h=>h.Contains("Space")) && hints.Any(h=>h.Contains("Ctrl+2")) && hints.Any(h=>h.Contains("Ctrl+H")) &&
                hints.Any(h=>h.Contains("Ctrl+O"))==!host && hints.Any(h=>h.Contains("Ctrl+S"))==!host,
                "Shortcut scope");
            Require(!editor.HandleShortcut(Key.Delete,0) && editor.HandleShortcut(Key.Escape,0) &&
                editor.Workspace.IsEnabled && editor.List.Items.Count==3,"Help isolation");
            Require(editor.HandleShortcut(Key.D2,ModifierKeys.Control),"Zoom to curve");
            Require(editor.HandleShortcut(Key.H,ModifierKeys.Control) && editor.Canvas.Hidden &&
                editor.HandleShortcut(Key.H,ModifierKeys.Control) && !editor.Canvas.Hidden,"Overlay toggle");
            Require(editor.HandleShortcut(Key.B,ModifierKeys.Control) && editor.Canvas.Compare,"Original");
            editor.DeactivateEditor(editor,EventArgs.Empty);
            Require(!editor.Canvas.Compare,"Compare survived focus loss");
            Console.WriteLine($"Layout host={host} {width} x {height} list={editor.CurveScroll.ActualHeight:F1}");
        }
        var image=editor.Canvas.Preview;
        for (int i=0;i<original.Features.Length;i++)
        {
            var eye=Eye(editor,i);
            Require(eye.ActualWidth>=24 && eye.ActualHeight>=24 && !eye.Focusable,"Eye click target");
            Click(eye);
            Require(!editor.Canvas.State!.Features[i].Visible && editor.Canvas.State.Map==original.Map &&
                editor.Canvas.Preview==image && editor.List.SelectedIndex==selected && editor.Canvas.Selected==selected &&
                Equals(eye.ToolTip,"Show curve"),"Hide by row without changing selection or correction");
            Click(eye);
            Require(editor.Canvas.State.Features[i].Visible && editor.Canvas.Selected==selected &&
                eye.ToolTip.ToString()!.StartsWith("Hide curve"),"Show by row");
        }
    }

    private static void HoverRow(ListBoxItem item,bool enter)
    {
        item.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount)
            { RoutedEvent=enter ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent });
    }

    private static async Task LimitsAndFormats(string directory,Photo photo)
    {
        Require(Editor.JpegWarning(Editor.OutputPath("photo.JpEg",1),8,false)?.Contains("lossy")==true &&
            Editor.JpegWarning(Editor.OutputPath("photo",2),16,true) is string warning &&
            warning.Contains("white") && warning.Contains("16 to 8") &&
            Editor.JpegWarning("photo.png",16,true)==null && Editor.JpegWarning("photo.tif",16,false)==null,
            "JPEG warnings must follow the resolved file type");
        string file=Path.Combine(directory,"limits.curvewarp");
        Trace Line(int y)=>new([Cubic.Line(new(45,y),new(255,y)),Cubic.Line(new(255,y),new(590,y))]);
        var state=new Session(photo).Bind(Line(90)).Bind(Line(300));
        for (int n=0;n<1200;n++)
        {
            int i=n%2;
            state=state.Edit(i,state.Features[i].Path.ConvertJoin(1,n%4<2?Tangent.Corner:Tangent.Auto));
        }
        state=state.Bind(Line(400));
        SessionFile.Save(file,"photo.png",new(state));
        var restored=SessionFile.Open(file).Restore(photo).State;
        Require(!SessionFile.CheckCapacity(restored) && restored.Features.Length==3 &&
            restored.Features.Zip(state.Features).All(pair=>EditHistory.Same(pair.First.Path,pair.Second.Path)) &&
            state.Pixels.SequenceEqual(restored.Pixels),"Compacted mode replay");

        var loose=state.Protect(0).Unbind(0).Rename(0,"Roof").Unbind(1).ToggleVisibility(1);
        Require(loose.Features.Count(f=>f.Unbound)==2 && loose.Features[0].WasProtected,
            "Multiple independent unbound curves");
        var refined=loose.Edit(0,Line(100)).Insert(0,0,.5);
        Require(refined.Map==loose.Map && refined.Pixels.SequenceEqual(loose.Pixels),"Unbound refinement");
        SessionFile.Save(file,"photo.png",new(refined,0),replace:true);
        var reopened=SessionFile.Open(file).Restore(photo).State;
        Require(reopened.Features[0] is { Unbound:true,WasProtected:true,Name:"Roof",Path.Parts.Length:3 } &&
            reopened.Features[1] is { Unbound:true,Visible:false },"Restore unbound curves");
        var rebound=reopened.Rebind(0).Rebind(1);
        Require(rebound.Map==reopened.Map && rebound.Source(0,0,0).Y==100 &&
            rebound.Source(1,0,0).Y==300 && rebound.Source(2,0,0).Y==400,
            "Solver order after rebinding earlier rows");
        SessionFile.Save(file,"photo.png",new(rebound,0),replace:true);
        var replay=SessionFile.Open(file).Restore(photo).State;
        Require(replay.Source(0,0,0).Y==100 && replay.Delete(1).Source(1,0,0).Y==400,
            "Replayed solver order after delete");
        Console.WriteLine("PASS multiple unbound curves, refinement, rebind and session replay");

        // Splits retain correspondence and cannot be coalesced like tangent modes.
        var split=new Session(photo).Bind(Line(90));
        for (int n=2;n<=512;n++)
        {
            var path=split.Features[0].Path;
            int part=Enumerable.Range(0,path.Parts.Length).MaxBy(i=>path.Knot(i+1)-path.Knot(i));
            split=split.Insert(0,part,.5);
            if (n>=511)
            {
                Require(SessionFile.CheckCapacity(split),"Missing early warning");
                SessionFile.Save(file,"photo.png",new(split,0),replace:true);
            }
        }
        var prior=File.ReadAllBytes(file);
        var over=split.Insert(0,0,.5);
        try { SessionFile.Save(file,"photo.png",new(over,0),replace:true); throw new Exception("Oversize file accepted"); }
        catch (InvalidDataException) {}
        Require(File.ReadAllBytes(file).SequenceEqual(prior),"Oversize replacement damaged prior session");
        var editor=new Editor();
        await editor.OpenSessionFile(file,_=>Path.Combine(directory,"photo.png"));
        var accepted=editor.Canvas.State!;
        Require(editor.SaveSession.IsEnabled && accepted.Features[0].Path.Parts.Length==513,"Restore at capacity");
        editor.InsertAnchor(0,.5);
        await editor.Pending;
        Require(editor.Canvas.State==accepted && !editor.HasUnsavedWork && editor.Status.Text.Contains("limit") &&
            await editor.SaveSessionFile(file,true),"Failed limit recovery");
        editor.Close();
        Console.WriteLine("PASS JPEG suffix and conversion warnings, 1200 mode edits, 511/512/513 records and safe retry");
    }

    private static async Task CheckReplacement(Editor editor,string source,string directory)
    {
        foreach (bool full in new[]{false,true})
        {
            var path=Editor.OutputPath(Path.Combine(directory,full ? "replace-full" : "replace-preview"),1);
            ExportTarget? Choose(bool yes) => ExportTarget.Choose(path,source,full,8,false,q=>q.Contains(path) && yes);
            try
            {
                ExportTarget.Choose(source,source,full,8,false,_=>throw new Exception("Offered to replace source"));
                throw new Exception("Accepted source as export");
            }
            catch (IOException) {}
            var fresh=Choose(false)!;
            File.WriteAllText(path,"prior");
            Require(Choose(false)==null && File.ReadAllText(path)=="prior","Decline overwrite");
            var approved=Choose(true)!;
            File.WriteAllText(path,"changed externally");
            if (full)
            {
                string? error=null;
                await editor.SaveFull(approved,message=>error=message);
                Require(error?.Contains("changed after confirmation")==true,"Full export detected stale approval");
                var saving=editor.SaveFull(Choose(true)!);
                Click(editor.CancelOperation);
                await saving;
                Require(File.ReadAllText(path)=="changed externally","Cancelled replacement preserved full export");
                await editor.SaveFull(Choose(true)!);
            }
            else
            {
                foreach (var target in new[]{fresh,approved})
                {
                    try { editor.SavePreview(target); throw new Exception("Overwrote a changed preview"); }
                    catch (IOException) {}
                    Require(File.ReadAllText(path)=="changed externally","Changed preview retained");
                }
                editor.SavePreview(Choose(true)!);
            }
            string reference=Path.Combine(directory,full ? "full.png" : "quick.png");
            Require(File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(reference)) &&
                !Directory.EnumerateFiles(directory,"*.tmp").Any(),"Confirmed replacement matches fresh export");
        }
        Console.WriteLine("PASS preview and full export confirmation, decline, cancellation, original and destination changes");
    }

    public static async Task Desktop(string directory,Photo photo)
    {
        await LimitsAndFormats(directory,photo);
        string PathFor(string name)=>Path.Combine(directory,name);
        var w=new Editor();
        void CheckSaveDefaults(string folder,string filename)
        {
            var source=w.Canvas.State!.Photo;
            var preview=w.CreatePreviewExportDialog(source);
            var full=w.CreateFullExportDialog(source);
            Require(preview.InitialDirectory==folder && preview.FileName==Path.GetFileNameWithoutExtension(filename)+"-preview.png",
                "Preview export defaults for "+filename);
            Require(full.InitialDirectory==folder && full.FileName==Path.GetFileNameWithoutExtension(filename)+"-corrected",
                "Full export defaults for "+filename);
            var dialog=w.CreateSessionSaveDialog();
            Require(dialog.InitialDirectory==folder && dialog.FileName==filename &&
                dialog.DefaultExt=="curvewarp" && dialog.OverwritePrompt,"Session save defaults for "+filename);
        }
        foreach (var (sourceFile,extension) in new[]{("photo.png",".png"),("source.JPEG",".jpg"),
            ("source.tiff",".tif"),("source.bmp",".png")})
        {
            await w.OpenDroppedFile(PathFor(sourceFile));
            Require(w.Metadata.Text.Contains(sourceFile),"Load export fixture "+sourceFile);
            var input=w.Canvas.State!.Photo;
            var export=w.CreateFullExportDialog(input);
            var output=Editor.OutputPath(export.FileName,export.FilterIndex);
            Require(output==Path.GetFileNameWithoutExtension(sourceFile)+"-corrected"+extension &&
                export.Filter.Split('|')[2*export.FilterIndex-1].Contains("*"+extension) &&
                w.CreatePreviewExportDialog(input).FileName.EndsWith("-preview.png"),
                "Source format and preview defaults for "+sourceFile);
            export.FilterIndex=extension==".png" ? 2 : 1;
            Require(Editor.OutputPath(export.FileName,export.FilterIndex).EndsWith(extension==".png" ? ".jpg" : ".png"),
                "Explicit format choice for "+sourceFile);
        }
        w.ClearSession();
        Console.WriteLine("PASS default full-resolution format for PNG, JPEG, TIFF and BMP");
        var file=PathFor("photo.png");
        var data=new DataObject(DataFormats.FileDrop,new[]{file});
        Require(w.Canvas.AllowDrop && w.DroppedFile(data,DragDropEffects.Copy|DragDropEffects.Move)==file &&
            w.DroppedFile(data,DragDropEffects.Move)==null &&
            w.DroppedFile(new DataObject(DataFormats.Text,file),DragDropEffects.Copy)==null &&
            w.DroppedFile(new DataObject(DataFormats.FileDrop,new[]{file,file}),DragDropEffects.Copy)==null &&
            w.DroppedFile(new DataObject(DataFormats.FileDrop,new[]{PathFor("draft.txt")}),DragDropEffects.Copy)==null &&
            PhotoFile.SupportsPath(PathFor("photo.TIFF")),"Only accept a single photo as a copy");
        var opening=w.OpenDroppedFile(file);
        Require(w.DroppedFile(data,DragDropEffects.Copy)==null,"Reject drops during loading");
        await opening;
        Require(w.Canvas.State!.Photo.Original.SequenceEqual(photo.Original) && w.Metadata.Text.Contains("photo.png"),
            "Open dropped photo on empty canvas");
        CheckSaveDefaults(directory,"photo.curvewarp");
        var original=w.Canvas.State;
        var broken=PathFor("broken.png");
        File.WriteAllText(broken,"invalid image");
        await w.OpenDroppedFile(broken);
        Require(w.Canvas.State==original && w.Metadata.Text.Contains("photo.png"),"Failed drop kept current photo");
        Require(!w.HasUnsavedWork && w.FullExport.IsEnabled && w.List.Items.Count==0 &&
            w.DrawingRow.Visibility==Visibility.Collapsed,"New photo has an empty curve list");
        Click(w.Draw);
        w.AddAnchor(new(55,90));
        Require(w.DrawingRow.Visibility==Visibility.Visible && w.List.Items.Count==0 &&
            w.CurveScroll.IsEnabled && !w.List.IsEnabled,"Temporary drawing row without a bound curve");
        Require(!w.HandleShortcut(Key.Space,0) && !w.PanGesture(MouseButton.Left) &&
            w.PanGesture(MouseButton.Right),"Only right-drag pans while drawing");
        w.BeginPan(new(40,40),MouseButton.Right);
        Require(w.HandleShortcut(Key.Escape,0) && w.Canvas.First!=null && !w.PanGesture(MouseButton.Left),
            "Escape during pan discarded the trace");
        Require(w.HandleShortcut(Key.Z,ModifierKeys.Control) && w.Canvas.First==null &&
            w.DrawingRow.Visibility==Visibility.Collapsed && w.HandleShortcut(Key.Y,ModifierKeys.Control) &&
            w.Canvas.First!=null && w.DrawingRow.Visibility==Visibility.Visible,"Drawing row follows anchor history");
        w.MethodPicker.SelectedIndex=2;
        Require(w.HandleShortcut(Key.Z,ModifierKeys.Control) && w.MethodPicker.SelectedIndex==0 &&
            w.Canvas.First!=null,"Sampling undo kept first anchor");
        Require(w.HandleShortcut(Key.Y,ModifierKeys.Control) && w.MethodPicker.SelectedIndex==2,"Draft sampling redo");
        Require(w.HandleShortcut(Key.Back,0) && w.Canvas.First==null && w.MethodPicker.SelectedIndex==2 &&
            w.HandleShortcut(Key.Z,ModifierKeys.Control) && w.Canvas.First!=null,"Undo point removal keeps sampling");
        Require(w.HandleShortcut(Key.Escape,0) && w.Canvas.First==null && w.MethodPicker.SelectedIndex==2 &&
            w.HandleShortcut(Key.Z,ModifierKeys.Control) && w.MethodPicker.SelectedIndex==0 &&
            w.Canvas.First==null,"Cancel draft retains independent sampling history");
        Click(w.Draw);
        w.AddAnchor(new(55,90));
        Require(w.HasUnsavedWork && w.Title.EndsWith(" *"),"First anchor");
        async Task<bool> Decide(Button button,Func<Task<bool>>? save=null)
        {
            var result=w.MayLeave(save);
            Require(w.LeavePrompt.Visibility==Visibility.Visible && !w.Workspace.IsEnabled,"Decision unavailable");
            Click(button);
            return await result;
        }
        var replacement=w.OpenDroppedFile(file);
        Require(w.LeavePrompt.Visibility==Visibility.Visible && w.DroppedFile(data,DragDropEffects.Copy)==null,
            "Ask before replacing an unsaved photo");
        Click(w.LeaveCancel);
        await replacement;
        Require(w.Canvas.State==original && w.Canvas.First!=null && w.HasUnsavedWork,"Cancel dropped photo replacement");
        Require(!await Decide(w.LeaveSave,()=>Task.FromResult(false)) && w.HasUnsavedWork,"Cancelled picker");
        var path=PathFor("draft.curvewarp");
        Require(await Decide(w.LeaveSave,()=>w.SaveSessionFile(path)) && !w.HasUnsavedWork,"Save before leaving");
        CheckSaveDefaults(directory,"photo.curvewarp");
        var prior=File.ReadAllBytes(path);
        w.AddAnchor(new(585,90));
        Require(!await Decide(w.LeaveSave,()=>w.SaveSessionFile(path)) && w.HasUnsavedWork,"Failed save");
        Require(!await Decide(w.LeaveSave,()=>{
            var task=w.SaveSessionFile(path,true);
            Click(w.CancelOperation);
            return task;
        }) && w.HasUnsavedWork && File.ReadAllBytes(path).SequenceEqual(prior),"Cancelled save");
        Require(w.HandleShortcut(Key.Enter,0),"Finish draft with Enter");
        await w.Pending;
        Require(w.HasUnsavedWork && w.Canvas.State!.Features.Length==1,"Bound edit");
        foreach (int y in new[]{220,370})
        {
            Click(y==220 ? w.DrawProtection : w.Draw);
            w.AddAnchor(new(55,y));
            w.AddAnchor(new(585,y));
            Require(w.HandleShortcut(Key.Enter,0),"Finish draft with Enter");
            await w.Pending;
        }
        Layout(w,false);
        var beforeDrawing=w.Canvas.State;
        var firstRow=w.List.Items[0];
        Click(w.Draw);
        w.AddAnchor(new(55,100));
        ((FrameworkElement)w.Content).UpdateLayout();
        Require(w.DrawingRow.Visibility==Visibility.Visible && w.List.Items.Count==3 &&
            w.List.Items[0]==firstRow && w.List.SelectedIndex==-1 && !w.InfluenceControls.IsEnabled &&
            w.DrawingRow.TranslatePoint(new(),w.CurveScroll).Y>=w.List.ActualHeight-w.CurveScroll.VerticalOffset,
            "Temporary row follows existing curves without changing selection to a draft");
        Require(w.HandleShortcut(Key.Escape,0) && w.DrawingRow.Visibility==Visibility.Collapsed &&
            w.Canvas.State==beforeDrawing && w.List.SelectedIndex==2,"Cancel removes only the drawing row");
        w.List.SelectedIndex=-1;
        Require(!w.InfluenceControls.IsEnabled && !w.Radius.IsEnabled && !w.SetRadius.IsEnabled &&
            !w.FullRadius.IsEnabled && w.Radius.Text=="","No radius without a selection");
        w.List.SelectedIndex=1;
        Require(!w.InfluenceControls.IsEnabled && w.Radius.Text=="","Protected radius unavailable");
        w.List.SelectedIndex=2;
        Require(w.InfluenceControls.IsEnabled && w.Radius.Text=="Full","Restore selected radius");
        var lockedFrame=w.Canvas.State!;
        var lockButton=CurveLock(w,1);
        Require(!lockButton.Focusable && lockButton.ActualWidth>=24 && lockButton.ActualHeight>=24,"Lock target");
        Click(Eye(w,1));
        Click(lockButton);
        await w.Pending;
        Require(w.Canvas.State!.Features[1] is { Visible:false,Unbound:true } &&
            w.Canvas.State.Pixels.SequenceEqual(lockedFrame.Pixels) && w.Canvas.Selected==2 && w.List.SelectedIndex==2 &&
            lockButton.ToolTip.ToString()!.StartsWith("Bind"),"Unbind hidden curve without changing selection");
        Click(w.Undo);
        await w.Pending;
        Require(w.Canvas.State!.Features[1] is { Visible:false,Protected:true } && w.Canvas.Selected==2,"Undo unbind");
        Click(w.Redo);
        await w.Pending;
        Click(CurveLock(w,1));
        await w.Pending;
        Require(w.Canvas.State!.Features[1] is { Visible:false,Protected:false,Unbound:false } &&
            w.Canvas.Selected==2,"Rebind hidden curve in place");
        Click(CurveLock(w,1));
        await w.Pending;
        Require(w.Canvas.State!.Features[1] is { Visible:false,Protected:true } &&
            CurveLock(w,1).ToolTip.ToString()!.StartsWith("Unbind"),"Relock after redo");
        Click(Eye(w,1));
        // At 5% zoom the two endpoints share the selected anchor's hit area.
        w.ZoomTo(new(0,0),.05);
        var lockedPoint=w.Canvas.View.Screen(new(55,220));
        w.List.SelectedIndex=0;
        w.UpdatePointer(lockedPoint);
        Require(w.Canvas.Cursor==CanvasCursors.MoveAnchor,"Selected editable anchor takes priority");
        w.List.SelectedIndex=1;
        w.UpdatePointer(lockedPoint);
        Require(w.Canvas.Cursor==CanvasCursors.Locked && !w.BeginDrag(lockedPoint),"Selected protection stays locked");
        w.List.SelectedIndex=2;
        Click(w.FitButton);
        Require(await w.SaveSessionFile(path,true) && !w.HasUnsavedWork,"Saved correction");
        var previous=w.Canvas.State!;
        var name=EditName(w,2);
        name.Text="Discard";
        Require(!w.HandleShortcut(Key.Delete,0) && !w.HandleShortcut(Key.P,0) &&
            w.HandleShortcut(Key.Escape,0) && !w.HasUnsavedWork && w.Canvas.State==previous,"Cancel rename");
        name=EditName(w,2);
        name.Text="  Horizon  ";
        Require(w.HandleShortcut(Key.Enter,0) && w.Canvas.State!.Features[2].Name=="Horizon" &&
            w.Canvas.State.Map==previous.Map && w.HasUnsavedWork,"Commit trimmed curve name");
        Click(w.Undo);
        await w.Pending;
        Require(!w.HasUnsavedWork && w.Canvas.State!.Features[2].Name==null,"Undo rename");
        Click(w.Redo);
        await w.Pending;
        Require(EditName(w,2).Text=="Horizon","Redo rename");
        w.HandleShortcut(Key.Escape,0);
        Click(CurveLock(w,2));
        await w.Pending;
        Click(CurveLock(w,2));
        await w.Pending;
        Click(CurveLock(w,2));
        await w.Pending;
        Require(w.Canvas.State!.Features[2].Name=="Horizon","Rebind named curve");
        EditName(w,2).Text="  ";
        Require(w.HandleShortcut(Key.Enter,0) && w.Canvas.State.Features[2].Name==null,"Restore automatic label");
        Click(w.Undo);
        await w.Pending;
        for (int i=0;i<4;i++) { Click(w.Undo); await w.Pending; }
        Require(!w.HasUnsavedWork,"Undo rebind and rename");
        Click(Eye(w,2));
        await w.Pending;
        Require(w.HasUnsavedWork,"Hidden curve");
        var hidden=(ListBoxItem)w.List.Items[2];
        HoverRow(hidden,true);
        Require(w.Canvas.Hovered==-1,"Hover cannot reveal hidden curves");
        HoverRow(hidden,false);
        Click(w.Undo);
        await w.Pending;
        Require(!w.HasUnsavedWork && await w.MayLeave(),"Undo back to save");
        Click(w.Redo);
        await w.Pending;
        Require(w.HasUnsavedWork,"Redo after save");
        w.SavePreview(PathFor("quick.png"));
        var exporting=w.SaveFull(PathFor("full.png"));
        Require(w.CancelOperation.Visibility==Visibility.Visible && (string)w.CancelOperation.Content=="Cancel export","Export cancellation label");
        await exporting;
        Require(w.HasUnsavedWork && File.Exists(PathFor("full.png")),"Export must not mark a session saved");
        await CheckReplacement(w,file,directory);
        var sessionData=new DataObject(DataFormats.FileDrop,new[]{path});
        var sessionPath=w.DroppedFile(sessionData,DragDropEffects.Copy);
        Require(sessionPath==path && w.DroppedFile(sessionData,DragDropEffects.Move)==null &&
            w.DroppedFile(new DataObject(DataFormats.FileDrop,new[]{path,file}),DragDropEffects.Copy)==null,
            "Only accept a single session as a copy");
        var dirty=w.Canvas.State;
        var cancelDrop=w.OpenDroppedFile(sessionPath!);
        Require(w.LeavePrompt.Visibility==Visibility.Visible,"Session drop checks unsaved work");
        Click(w.LeaveCancel);
        await cancelDrop;
        Require(w.HasUnsavedWork && w.Canvas.State==dirty,"Keep unsaved work on cancelled session drop");
        var reopen=w.OpenDroppedFile(path,_=>throw new Exception("Unexpected original lookup"));
        Click(w.LeaveDiscard);
        await reopen;
        Require(!w.HasUnsavedWork && w.Canvas.State!.Features[2].Visible &&
            ReferenceEquals(w.Canvas.State.Photo,dirty!.Photo),"Restored dropped session on matching photo");
        Require(!w.Undo.IsEnabled && !w.Redo.IsEnabled,"Session load created history");
        w.MethodPicker.SelectedIndex=3;
        Require(w.HasUnsavedWork,"Interpolation change");
        Require(w.HandleShortcut(Key.Z,ModifierKeys.Control) && !w.HasUnsavedWork &&
            w.MethodPicker.SelectedIndex==0 && w.Redo.IsEnabled,"Undo to saved interpolation");
        Require(w.HandleShortcut(Key.Y,ModifierKeys.Control) && w.HasUnsavedWork &&
            w.MethodPicker.SelectedIndex==3 && w.HandleShortcut(Key.Z,ModifierKeys.Control),"Redo interpolation");
        w.AntiAlias.IsChecked=false;
        Require(w.HasUnsavedWork && !w.Redo.IsEnabled,"Anti-alias branches history");
        Click(w.ClosePhoto);
        Click(w.LeaveCancel);
        await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Background);
        Require(w.HasUnsavedWork && w.Canvas.State!=null,"Cancel close");
        Click(w.ClosePhoto);
        Click(w.LeaveDiscard);
        await w.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Background);
        Require(!w.HasUnsavedWork && w.Canvas.State==null,"Discard on close");
        var upper=PathFor("saved.CURVEWARP");
        File.Copy(path,upper);
        Require(w.DroppedFile(new DataObject(DataFormats.FileDrop,new[]{upper}),DragDropEffects.Copy)==upper,
            "Uppercase session extension");
        await w.OpenDroppedFile(upper,_=>throw new Exception("Unexpected original lookup"));
        Require(w.List.Items.Count==3 && !w.HasUnsavedWork,"Drop session onto empty canvas and auto-open adjacent original");
        await w.OpenDroppedFile(file);
        w.AntiAlias.IsChecked=!w.AntiAlias.IsChecked;
        var replacing=w.OpenDroppedFile(PathFor("full.png"));
        Click(w.LeaveDiscard);
        await replacing;
        Require(w.Metadata.Text.Contains("full.png") && !w.HasUnsavedWork,"Replace photo after discard");
        var other=w.Canvas.State;
        var moved=Directory.CreateDirectory(PathFor("moved")).FullName;
        var movedSession=Path.Combine(moved,"renamed.curvewarp");
        File.Copy(path,movedSession);
        var sibling=Path.Combine(moved,"photo.png");
        async Task ExpectPrompt(string reason)
        {
            bool asked=false;
            await w.OpenDroppedFile(movedSession,_=>{ asked=true; return null; });
            Require(asked && w.Canvas.State==other && !w.HasUnsavedWork,reason);
            CheckSaveDefaults(directory,"full.curvewarp");
        }
        await ExpectPrompt("Missing original offers manual location");
        File.WriteAllText(sibling,"broken image");
        await ExpectPrompt("Unreadable original offers manual location");
        File.Copy(PathFor("full.png"),sibling,true);
        await ExpectPrompt("Wrong same-name image offers manual location");
        var renamed=PathFor("summer.trip.png");
        File.Copy(file,renamed);
        await w.OpenSessionFile(movedSession,_=>renamed);
        CheckSaveDefaults(directory,"summer.trip.curvewarp");
        Require(w.Metadata.Text.Contains("summer.trip.png") && !w.Metadata.Text.Contains(directory),
            "Show only the selected photo name");
        await w.OpenSessionFile(movedSession,_=>throw new Exception("Already open"));
        CheckSaveDefaults(directory,"summer.trip.curvewarp");
        var separate=Path.Combine(moved,"separate.curvewarp");
        Require(await w.SaveSessionFile(separate) && SessionFile.Open(separate).OriginalName=="summer.trip.png",
            "Save only the original basename");
        CheckSaveDefaults(directory,"summer.trip.curvewarp");
        await w.OpenDroppedFile(PathFor("full.png"));
        File.Copy(file,sibling,true);
        await w.OpenSessionFile(movedSession,_=>throw new Exception("Unexpected original lookup"));
        Require(w.Canvas.State!=other && w.List.Items.Count==3 && w.Metadata.Text.Contains("photo.png") &&
            w.Canvas.State!.Photo.Original.SequenceEqual(photo.Original) && !w.HasUnsavedWork,
            "Moved session reopens neighboring original despite different open photo");
        CheckSaveDefaults(moved,"photo.curvewarp");
        Console.WriteLine("PASS session and export defaults for opened, relocated and adjacent originals");
        w.ClearSession();
        await w.OpenDroppedFile(PathFor("full.png"));
        other=w.Canvas.State;
        Console.WriteLine("PASS neighboring original, moved pair and manual fallback");
        var damaged=PathFor("damaged.curvewarp");
        File.WriteAllText(damaged,"invalid session");
        await w.OpenDroppedFile(damaged,_=>file);
        Require(w.Canvas.State==other && w.Metadata.Text.Contains("full.png"),"Refuse damaged session drop");
        w.Close();
        Console.WriteLine("PASS session drops, unsaved work, locating original and invalid files");
        Console.WriteLine("PASS Desktop workspace, draft, Save/Discard/Cancel, cancelled and failed saves, history and output.");
    }
}
