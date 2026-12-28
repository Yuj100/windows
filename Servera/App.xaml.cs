using Microsoft.UI.Xaml;

namespace Servera;

public partial class App : Application
{
    private MainWindow? _window;

    public App() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow(Arguments.Read(Environment.GetCommandLineArgs()));
        _window.Activate();
    }
}
