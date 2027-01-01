using System.Reflection;
using System.Windows;

namespace CurveWarp.Desktop;

internal partial class AboutWindow : Window
{
    internal AboutWindow(bool photoshop)
    {
        InitializeComponent();
        Product.Text=photoshop ? "Curve Warp for Photoshop" : "Curve Warp Desktop";
        var version=typeof(Editor).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion.Split('+');
        Release.Text=$"Version {version[0]}";
        if (version is [_,var metadata] && metadata.Split('.') is ["build",var number,..])
            Release.Text+=$"   ·   Build {number}";
    }

    private void Dismiss(object sender,RoutedEventArgs e) => Close();
}
