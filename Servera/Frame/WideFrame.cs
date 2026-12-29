using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Servera.Core;
using Servera.Core.Frame;
using Servera.Core.Model;
using Servera.Look;
using Servera.Map;
using Servera.Pages;
using Windows.System;

namespace Servera.Frame;

/// <summary>One bar over one page. The page lies under the bar and fades out there.</summary>
internal sealed partial class WideFrame : UserControl
{
    private readonly Installation _installation;
    private readonly Route _route;
    private readonly Arguments _arguments;
    private readonly Approach _approach = new();
    /// <summary>What has the keys when another page comes: else they would go to the first button of the bar.</summary>
    private readonly UserControl _page;
    private readonly LinearGradientBrush _fade = new() { StartPoint = new(0, 0), EndPoint = new(0, 1) };
    private HomePlace _home;
    private int _step;

    public WideFrame(Installation installation, Route route, Arguments arguments)
    {
        (_installation, _route, _arguments) = (installation, route, arguments);
        _page = new() { Content = _approach, IsTabStop = true, UseSystemFocusVisuals = false };
        Bar = new(installation, route);
        // The bar's words change, and what is a word now must not drag or maximize the window.
        TitleBar = new() { Content = Bar, IsTabStop = false, AutoRefreshDragRegions = true };
        Content = new Grid
        {
            Background = Inks.Of("bg"),
            Children = { _page, new Border { Height = BarRoom.Height + 28, VerticalAlignment = VerticalAlignment.Top, Background = _fade, IsHitTestVisible = false }, new Border { VerticalAlignment = VerticalAlignment.Top, Child = TitleBar } },
        };
        AddKeys();
        AddHandler(PointerPressedEvent, new PointerEventHandler(Side), true);
        route.Changed += was =>
        {
            _page.Focus(FocusState.Programmatic);
            Bar.Refresh();
            _ = Show(was);
        };
        Loaded += (_, _) => _page.Focus(FocusState.Programmatic);
    }

    public Bar Bar { get; }
    public TitleBar TitleBar { get; }

    /// <summary>The map in view.</summary>
    public MapView? Map => _approach.Open?.Pages.Page?.Tag as MapView;

    public void Dress()
    {
        var bg = Inks.Colour("bg");
        _fade.GradientStops.Clear();
        _fade.GradientStops.Add(new() { Color = bg, Offset = 0 });
        _fade.GradientStops.Add(new() { Color = bg, Offset = (BarRoom.Height - 4) / (BarRoom.Height + 28) });
        _fade.GradientStops.Add(new() { Color = Windows.UI.Color.FromArgb(0, bg.R, bg.G, bg.B), Offset = 1 });
        foreach (var page in _approach.Pages) { if (page.Tag is MapView map) map.Dark = Inks.Dark; }
    }

    // MARK: The page

    /// <summary>A project comes closer out of its card and goes back into it. Everywhere else one page goes and the other comes.</summary>
    /// <param name="was">Where the window was, or null when it opens.</param>
    public async Task Show(Place? was = null)
    {
        var place = _route.Place;
        var step = ++_step;
        if (_installation.Project(place.Project) is not { } project)
        {
            Stage(place.Home);
            _approach.Leave();
            return;
        }
        var view = _approach.Come(project.Id, atOnce: was == null);
        // Also when it was on its way back and is turned around.
        if (view.Place is { } there && SamePage(there, place)) return;
        var page = await Page(project, place);
        // Someone went on before it was there.
        if (step == _step) view.Turn(page, place);
    }

    /// <summary>What there is behind a project. It is made when it is looked at first, and stays as it was left.</summary>
    /// <param name="anew">With what the installation says now.</param>
    private void Stage(HomePlace home, bool anew = false)
    {
        var now = _approach.Stage.Page;
        if (now != null && _home == home && !anew) return;
        // Asked for again, the projects stay where they stood.
        var (held, taken) = _home == home && now is ProjectsPage seen ? (seen.Order, seen.Taken) : ([], null);
        // Under a project nobody sees it change.
        var fades = now != null && _home != home && _approach.Open == null;
        _approach.Turn(home == HomePlace.Projects ? new ProjectsPage(_installation, _route, held) : new ComingPage(home.ToString()), fades);
        _home = home;
        if (taken is not { } card) return;
        _approach.UpdateLayout();
        (_approach.Stage.Page as ICards)?.Take(card);
    }

    private bool SamePage(Place a, Place b) => a.Project == b.Project && a.ProjectPlace == b.ProjectPlace && In(a) == In(b);

    /// <summary>The environment in view, also where the place does not name it.</summary>
    private Guid? In(Place place) => place.Environment ?? _installation.Project(place.Project)?.Environments?.FirstOrDefault()?.Id;

    private async Task<FrameworkElement> Page(ProjectSummary project, Place place)
    {
        if (place.ProjectPlace != ProjectPlace.Services) return new ComingPage(place.ProjectPlace.ToString());
        var scene = await _installation.Scene(project, In(place), _arguments.Services);
        var map = new MapView(scene, Inks.Dark, _arguments.Scaling) { Room = new(24, BarRoom.Height + 32, 24, 92) };
        // A swap chain takes no part in its own opacity, but in that of what holds it.
        return new Grid { Tag = map, Children = { map } };
    }

    // MARK: The ways about by hand

    private void AddKeys()
    {
        const VirtualKeyModifiers none = VirtualKeyModifiers.None, ctrl = VirtualKeyModifiers.Control, alt = VirtualKeyModifiers.Menu;
        KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        Key(VirtualKey.Left, alt, _route.Back);
        Key(VirtualKey.Right, alt, _route.Forward);
        Key(VirtualKey.Up, alt, _route.Farther);
        Key(VirtualKey.Escape, none, _route.Farther);
        Key((VirtualKey)188, ctrl, () => _route.Home(HomePlace.Settings));
        foreach (var key in new[] { (VirtualKey.F5, none), (VirtualKey.R, ctrl) }) Key(key.Item1, key.Item2, () => _ = Refresh());
        for (var i = 0; i < 9; i++)
        {
            var place = i;
            foreach (var pad in new[] { VirtualKey.Number1, VirtualKey.NumberPad1 })
            {
                Key(pad + i, ctrl, () => Bar.Open(place));
                Key(pad + i, none, () => Bar.Open(place));
            }
        }

        void Key(VirtualKey key, VirtualKeyModifiers with, Action then)
        {
            var accelerator = new KeyboardAccelerator { Key = key, Modifiers = with };
            accelerator.Invoked += (_, e) =>
            {
                // A key alone does nothing while someone types, or while something lies over the page.
                if (with == none && Busy) return;
                e.Handled = true;
                then();
            };
            KeyboardAccelerators.Add(accelerator);
        }
    }

    private bool Busy =>
        FocusManager.GetFocusedElement(XamlRoot) is TextBox or RichEditBox or PasswordBox || VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Any(one => one.Child is not ToolTip);

    /// <summary>The two buttons at the side of a mouse, wherever it is.</summary>
    private void Side(object sender, PointerRoutedEventArgs e)
    {
        var kind = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        if (kind == PointerUpdateKind.XButton1Pressed) _route.Back();
        else if (kind == PointerUpdateKind.XButton2Pressed) _route.Forward();
    }

    private async Task Refresh()
    {
        await _installation.Load();
        Bar.Refresh();
        // The demo's maps do not change, and one that is looked at stays as it is.
        Stage(_home, anew: true);
    }
}
