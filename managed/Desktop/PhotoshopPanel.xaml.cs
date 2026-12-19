using System.Windows;
using System.Windows.Controls;

namespace CurveWarp.Desktop;

internal partial class PhotoshopPanel : UserControl
{
    internal PhotoshopPanel(string details)
    {
        InitializeComponent();
        Details.Text=details;
    }

    private void Cancel(object sender,RoutedEventArgs e) => Window.GetWindow(this).Close();
}
