using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core.Map;
using Servera.Core.Model;
using Servera.Map;

namespace Servera;

/// <summary>The window: for now a project's map, on the demo.</summary>
internal sealed partial class MainWindow : Window
{
    /// <summary>The bar's height. It is not here yet, but the map leaves its room.</summary>
    private const double Bar = 56;

    private readonly Arguments _arguments;
    private readonly Grid _root = new();
    private readonly DemoClient _client = new();

    public MainWindow(Arguments arguments)
    {
        _arguments = arguments;
        Title = "Servera";
        ExtendsContentIntoTitleBar = true;
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 800;
            presenter.PreferredMinimumHeight = 520;
            if (arguments.Measure != null) presenter.Maximize();
        }
        if (arguments.Dark is { } dark) _root.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        Content = _root;
        _root.Loaded += async (_, _) => await Open();
    }

    private async Task Open()
    {
        var scene = await _client.Scene(_arguments.At?.Split('/').LastOrDefault() ?? "storefront", _arguments.Services);
        var map = new MapView(scene, Dark, _arguments.Scaling) { Room = new(24, Bar + 32, 24, 92) };
        Dress();
        _root.ActualThemeChanged += (_, _) => { map.Dark = Dark; Dress(); };
        _root.Children.Add(map);
#if DEBUG || MEASURE
        if (_arguments.Measure is { } file) { await map.Measure(file, _arguments); Close(); }
#endif
    }

    private bool Dark => _root.ActualTheme == ElementTheme.Dark;

    /// <summary>The window's own buttons lie on the map.</summary>
    private void Dress()
    {
        var bar = AppWindow.TitleBar;
        (bar.ButtonBackgroundColor, bar.ButtonInactiveBackgroundColor) = (Colors.Transparent, Colors.Transparent);
        bar.ButtonForegroundColor = Dark ? Colors.White : Colors.Black;
    }
}
