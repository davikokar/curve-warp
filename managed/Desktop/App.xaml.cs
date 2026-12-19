using System.Windows;
namespace CurveWarp.Desktop;
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length==0 || e.Args[0]!="--photoshop")
        {
            new Editor().Show();
            return;
        }
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
        PhotoshopSession.Run(this,e.Args);
    }
}
