using Avalonia.Controls;

namespace Jot.App.MainWindow;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Title = $"Jot - {VersionInfo.VERSION}";
    }
}
