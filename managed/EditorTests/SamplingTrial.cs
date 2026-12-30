using System.IO;
using System.Windows.Threading;
using CurveWarp.Desktop;
using CurveWarp.Editing;
using CurveWarp.Geometry;
using CurveWarp.Imaging;

// FR-SESSION-007, AC-014/025. Run the two phases in separate editor processes.
static class SamplingTrial
{
    static void Wait(Task work)
    {
        var dispatcher=Dispatcher.CurrentDispatcher;
        var frame=new DispatcherFrame();
        work.ContinueWith(_=>dispatcher.BeginInvoke(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
        work.GetAwaiter().GetResult();
    }

    public static void Run(string directory,bool save)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string FileAt(string name)=>Path.Combine(directory,name);
        var source=FileAt("photo.png");
        var photo=PhotoFile.Load(source);
        if (save) Wait(WorkspaceTrial.Desktop(directory,photo));
        var editor=new Editor();
        void Open(string name)=>Wait(editor.OpenSessionFile(FileAt(name+".curvewarp"),_=>source));
        void Require(bool condition,string reason)
        {
            if (!condition) throw new Exception(reason+": "+editor.Status.Text);
        }
        if (save)
        {
            Trace Line(int y)=>new([Cubic.Line(new(50,y),new(575,y))]);
            var state=new Session(photo).Bind(Line(135)).Bind(Line(360)).Edit(0,Line(177));
            SessionFile.Save(FileAt("start.curvewarp"),"photo.png",new(state,0));
            Open("start");
        }
        foreach (var method in Enum.GetValues<Interpolation>())
        foreach (bool aa in new[]{false,true})
        {
            var name=$"{method}-{aa}";
            if (save)
            {
                editor.MethodPicker.SelectedIndex=(int)method;
                editor.AntiAlias.IsChecked=aa;
                Wait(editor.SaveSessionFile(FileAt(name+".curvewarp")));
                var saved=editor.Canvas.State;
                editor.AntiAlias.IsChecked=!aa;
                editor.MethodPicker.SelectedIndex=((int)method+1)%4;
                bool Step(System.Windows.Input.Key key)=>editor.HandleShortcut(key,System.Windows.Input.ModifierKeys.Control);
                Require(Step(System.Windows.Input.Key.Z) && Step(System.Windows.Input.Key.Z) &&
                    !editor.HasUnsavedWork && editor.Canvas.State==saved,"Undo to saved settings");
                Require(Step(System.Windows.Input.Key.Y) && Step(System.Windows.Input.Key.Y) &&
                    editor.HasUnsavedWork && Step(System.Windows.Input.Key.Z) && Step(System.Windows.Input.Key.Z) &&
                    !editor.HasUnsavedWork && editor.Canvas.State==saved,"Redo and restore before export");
            }
            else
            {
                editor.MethodPicker.SelectedIndex=((int)method+1)%4;
                editor.AntiAlias.IsChecked=!aa;
                var previous=editor.Canvas.State;
                Open(name);
                Require(editor.Canvas.State!=previous && editor.MethodPicker.SelectedIndex==(int)method &&
                    editor.AntiAlias.IsChecked==aa,"Settings not restored for "+name);
            }
            var png=FileAt(name+(save ? "-before.png" : "-after.png"));
            Wait(editor.SaveFull(png));
            Require(File.Exists(png),"Missing export");
        }
        if (!save)
        {
            editor.MethodPicker.SelectedIndex=3;
            editor.AntiAlias.IsChecked=false;
            var initial=editor.Canvas.State;
            foreach (var bad in Directory.GetFiles(directory,"bad-*.curvewarp"))
            {
                Wait(editor.OpenSessionFile(bad,_=>source));
                Require(editor.Canvas.State==initial && editor.MethodPicker.SelectedIndex==3 &&
                    editor.AntiAlias.IsChecked==false && editor.FullExport.IsEnabled,"Invalid file changed current work");
            }
            Open("legacy");
            Require(editor.Canvas.State!=initial && editor.MethodPicker.SelectedIndex==0 &&
                editor.AntiAlias.IsChecked==true && editor.Status.Text.Contains("Version 1"),"Legacy fallback");
            Wait(editor.SaveSessionFile(FileAt("migrated.curvewarp")));
        }
        editor.Close();
    }
}
