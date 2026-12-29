using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Frame;
using Servera.Core.Model;
using Servera.Look;
using Windows.Foundation;

namespace Servera.Frame;

/// <summary>
/// The bar: on the left where one is, a path whose names lead back or change over; in the middle the places of what is open,
/// as words; on the right the same few things everywhere. It has no ground: the page fades out under it.
/// </summary>
internal sealed partial class Bar : Panel
{
    /// <summary>The bar's things stand on the line of the window's own buttons, which are lower than the bar.</summary>
    private const double Line = 48;
    private const double Edge = 8;

    private readonly Installation _installation;
    private readonly Route _route;
    private readonly PathRow _path = new();
    private readonly PlaceWords _places;
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly StateControl _state;
    private readonly PersonMenu _person;
    private (double Path, double Start, double Places) _fit;

    public Bar(Installation installation, Route route)
    {
        (_installation, _route) = (installation, route);
        _places = new(route);
        _state = new(installation, route);
        _person = new(installation, route);
        // Search and Add have their room; they come with their pages.
        foreach (var (icon, name) in new[] { (Icons.Search, "Search"), (Icons.Plus, "New Project") })
        {
            var button = Parts.Quiet(new Grid { Width = 36, Children = { Icons.Drawn(icon, 18, Inks.Of("fg-muted")) } }, name);
            button.IsEnabled = false;
            _actions.Children.Add(button);
        }
        _actions.Children.Add(_state);
        _actions.Children.Add(_person);
        Children.Add(_path);
        Children.Add(_places);
        Children.Add(_actions);
    }

    /// <summary>Goes to the place with this number, counted from 0.</summary>
    public void Open(int place) => _places.Open(place);

    /// <summary>Says anew where the window is.</summary>
    public void Refresh()
    {
        _places.Refresh();
        _state.Refresh();
        _person.Refresh();
        _path.Clear();
        _path.Add(Home());
        if (_installation.Project(_route.Place.Project) is { } project) NamesIn(project);
        else _path.Add(new PathLabel(Workspace), Turn.Last);
    }

    /// <summary>Someone alone in the only workspace sees the product's name.</summary>
    private string Workspace => _installation.Me?.Workspaces is { Count: > 1 } several ? several[0].Name : "Servera";

    private Button Home()
    {
        var mark = Parts.Quiet(new Grid { Width = 36, Children = { Icons.Mark(20, Inks.Of("fg")) } }, "All projects", "All Projects");
        mark.Click += (_, _) => _route.Home();
        return mark;
    }

    private void NamesIn(ProjectSummary project)
    {
        var place = _route.Place;
        EnvironmentSummary[] environments = [.. project.Environments ?? []];
        var several = environments.Length > 1;
        _path.Add(
            Menu(project.Name, "Project", _installation.Projects.ByUse().Select(one => (Says(one), one.Id == project.Id, (Action)(() => _route.Open(one.Id, _route.Place.ProjectPlace))))),
            several ? Turn.First : Turn.Last, several ? PathPart.Known(project.Name, 112) : 0);
        if (!several) return;
        _path.Add(Text.Say("/", "lead", "fg-subtle").InBar());
        var here = environments.FirstOrDefault(one => one.Id == place.Environment) ?? environments[0];
        _path.Add(Menu(here.Name, "Environment", environments.Select(one => (one.Name, one == here, (Action)(() => _route.Go(_route.Place with { Environment = one.Id }))))), Turn.Last);

        // Only what is not as it should be needs words.
        static string Says(ProjectSummary one) => ProjectNote.Of(one) is { Tone: Tone.Danger or Tone.Warning } note ? $"{one.Name} – {note.Whole}" : one.Name;
    }

    /// <summary>A name with its neighbours behind it.</summary>
    private static Button Menu(string name, string what, IEnumerable<(string Name, bool Here, Action Open)> all)
    {
        var button = Parts.Quiet(new PathLabel(name, menu: true), $"{what}: {name}", what);
        var menu = Parts.Menu();
        foreach (var (label, here, open) in all)
        {
            var row = new ToggleMenuFlyoutItem { Text = label, IsChecked = here, FontFamily = Text.Inter, FontSize = DesignTokens.Type("body") };
            row.Click += (_, _) => open();
            menu.Items.Add(row);
        }
        button.Flyout = menu;
        return button;
    }

    // MARK: The room

    // Everything is measured here and only placed below: what is measured again while it is placed is laid out without end.
    protected override Size MeasureOverride(Size available)
    {
        var window = XamlRoot.Size.Width;
        var width = Math.Min(available.Width, window);
        _state.Tight = window < BarRoom.Roomy;
        _places.Air = BarRoom.Air(_places.Count, window);
        foreach (var child in Children) child.Measure(new(double.PositiveInfinity, Line));
        // The places stand in the middle of the window, not of what its buttons leave.
        _fit = BarRoom.Fit(window - 2 * Edge, _path.DesiredSize.Width, _places.DesiredSize.Width, _actions.DesiredSize.Width + window - width);
        _path.Measure(new(_fit.Path, Line));
        _places.Measure(new(_fit.Places, Line));
        return new(width, BarRoom.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        Put(_path, Edge, _fit.Path);
        Put(_places, Edge + _fit.Start, _fit.Places);
        Put(_actions, size.Width - Edge - _actions.DesiredSize.Width, _actions.DesiredSize.Width);
        return size;

        static void Put(UIElement part, double x, double width) => part.Arrange(new(x, (Line - part.DesiredSize.Height) / 2, width, part.DesiredSize.Height));
    }
}

/// <summary>A name in the path. One with a menu says so.</summary>
internal sealed partial class PathLabel : Grid
{
    public PathLabel(string text, bool menu = false)
    {
        Height = 36;
        Padding = new(10, 0, 10, 0);
        ColumnSpacing = 6;
        ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Children.Add(Text.Say(text, "lead", weight: FontWeights.SemiBold).InBar());
        if (!menu) return;
        var arrow = Icons.Drawn(Icons.ChevronDown, 14, Inks.Of("fg-subtle"));
        SetColumn(arrow, 1);
        Children.Add(arrow);
    }
}

/// <summary>The names of the path beside each other. Where they have less room than they want, one after the other gives way.</summary>
internal sealed partial class PathRow : Panel
{
    private const double Gap = 2;
    private readonly List<(Turn Turn, double Keeps)> _ways = [];

    public void Add(UIElement part, Turn turn = Turn.Never, double keeps = 0)
    {
        _ways.Add((turn, keeps));
        Children.Add(part);
    }

    public void Clear()
    {
        _ways.Clear();
        Children.Clear();
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in Children) child.Measure(new(double.PositiveInfinity, available.Height));
        var gaps = Gap * Math.Max(0, Children.Count - 1);
        // Sizes are rounded to the screen's points on their way, and a name must not be cut for that.
        var widths = PathPart.Share(available.Width - gaps + 1, Children.Select((child, i) => new PathPart(child.DesiredSize.Width, _ways[i].Turn, _ways[i].Keeps)).ToArray());
        for (var i = 0; i < widths.Length; i++) { if (widths[i] < Children[i].DesiredSize.Width) Children[i].Measure(new(widths[i], available.Height)); }
        return new(Children.Sum(child => child.DesiredSize.Width) + gaps, Children.Select(child => child.DesiredSize.Height).DefaultIfEmpty().Max());
    }

    protected override Size ArrangeOverride(Size size)
    {
        double x = 0;
        foreach (var child in Children)
        {
            // Of the gap a hair is the name's: at 125% its room is rounded, and it would be cut.
            child.Arrange(new(x, (size.Height - child.DesiredSize.Height) / 2, child.DesiredSize.Width + 1, child.DesiredSize.Height));
            x += child.DesiredSize.Width + Gap;
        }
        return size;
    }
}
