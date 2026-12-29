using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Servera.Core.Model;
using Servera.Frame;
using Servera.Look;
using Servera.Map;

namespace Servera;

/// <summary>A window on an installation: for now the demo.</summary>
internal sealed partial class MainWindow : Window
{
    private readonly Arguments _arguments;
    private readonly Installation _installation = new();
    private readonly Route _route;
    private readonly WideFrame _frame;

    public MainWindow(Arguments arguments)
    {
        _arguments = arguments;
        _route = new(arguments.At is { } at ? Place.Of(at) : null);
        _frame = new(_installation, _route, arguments);
        Title = "Servera";
        ExtendsContentIntoTitleBar = true;
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            // Where Windows snaps it to a part of the screen, it still fits. The size is in the screen's points.
            _frame.OnScale(scale => (presenter.PreferredMinimumWidth, presenter.PreferredMinimumHeight) = ((int)Math.Ceiling(500 * scale), (int)Math.Ceiling(330 * scale)));
            if (arguments.Measure != null) presenter.Maximize(); else _ = new WindowKeeper(this, presenter);
        }
        Content = _frame;
        SetTitleBar(_frame.TitleBar);
        _frame.OnScale(_ => End());
        _frame.SizeChanged += (_, _) => End();
        Wear();
        _frame.ActualThemeChanged += (_, _) => Dress();
        _frame.Loaded += async (_, _) => await Open();
        Kept.Changed += Wear;
        Closed += (_, _) => Kept.Changed -= Wear;
    }

    private async Task Open()
    {
        Dress();
        await _installation.Load();
        // As in the other apps' demo, a project can be called by its name.
        if (_arguments.At?.Split('/') is ["", "projects", var name, .. var rest] && _installation.Projects.FirstOrDefault(one => one.Name == name) is { } project)
        {
            _route.Go(Place.Of(string.Join('/', ["/projects", project.Id.ToString(), .. rest]))!);
        }
        _frame.Bar.Refresh();
        await _frame.Show();
        if (_frame.Map == null) _ = MapPainter.Prepare();
#if DEBUG || MEASURE
        if (_arguments.Measure is { } file && _frame.Map is { } map) { await map.Measure(file, _arguments); Close(); }
#endif
    }

    /// <summary>
    /// The SDK's title bar (2.7) takes the width of the window's buttons, which is in the screen's points, for one of its own. At
    /// 200% it would leave twice their room.
    /// </summary>
    private void End()
    {
        var buttons = AppWindow.TitleBar.RightInset;
        _frame.TitleBar.Margin = new(0, 0, buttons / _frame.XamlRoot.RasterizationScale - buttons, 0);
    }

    /// <summary>Light, dark, or as Windows is.</summary>
    private void Wear()
    {
        var dark = _arguments.Dark ?? Kept.Now.Appearance switch { Appearance.Light => false, Appearance.Dark => true, _ => (bool?)null };
        _frame.RequestedTheme = dark switch { true => ElementTheme.Dark, false => ElementTheme.Light, _ => ElementTheme.Default };
    }

    /// <summary>The colours of what is in the window, and of its own buttons, which lie on the page.</summary>
    private void Dress()
    {
        Inks.Wear(_frame.ActualTheme == ElementTheme.Dark);
        _frame.Dress();
        var bar = AppWindow.TitleBar;
        (bar.ButtonBackgroundColor, bar.ButtonInactiveBackgroundColor) = (Colors.Transparent, Colors.Transparent);
        (bar.ButtonForegroundColor, bar.ButtonInactiveForegroundColor) = (Inks.Colour("fg"), Inks.Colour("fg-subtle"));
        (bar.ButtonHoverForegroundColor, bar.ButtonHoverBackgroundColor) = (Inks.Colour("fg"), Inks.Colour("surface-2"));
        (bar.ButtonPressedForegroundColor, bar.ButtonPressedBackgroundColor) = (Inks.Colour("fg"), Inks.Colour("surface-3"));
    }
}
