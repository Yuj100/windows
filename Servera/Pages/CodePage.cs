using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Servera.Core.Frame;
using Servera.Core.Model;
using Servera.Look;
using Windows.System;
using Canvas = Microsoft.UI.Xaml.Controls.Canvas;

namespace Servera.Pages;

/// <summary>The code of a function, as large as the page. Until someone can sign in, it is read here and written nowhere.</summary>
internal sealed partial class CodePage : UserControl
{
    private const double Tools = 60, Column = 232;
    /// <summary>The file that was open last, as long as the app runs.</summary>
    private static readonly Dictionary<(Guid Service, Guid? Environment), string> Opened = [];
    private readonly OpenService _service;
    private readonly CodeView _view = new();
    private readonly CodeFind _find;
    private readonly Grid _all = new()
    {
        ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } },
        RowDefinitions = { new() { Height = new(Tools) }, new() { Height = new(1, GridUnitType.Star) } },
    };
    private FunctionCode? _code;
    private CodeNames? _names;
    /// <summary>There was room for things side by side when it was laid out.</summary>
    private bool _wide = true;

    public CodePage(OpenService service)
    {
        _service = service;
        _find = new(_view, () => LetGo()) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 0, 20, 0) };
        Canvas.SetZIndex(_find, 1);
        Content = _all;
        Put(Bones(), 1, 0, 3);
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
        KeyDown += (_, e) => { if (e.Key == VirtualKey.F3 && _find.Parent != null) _find.Next(); };
    }

    private (Guid, Guid?) Key => (_service.Item.Service.Id, _service.Project.Environment);

    public async Task Load()
    {
        var code = await _service.Ask("code", Answers.Default.FunctionCode);
        // What was read stays, and where someone is in it.
        if (_code != null && (code == null || code.Source == _code.Source && code.Ordered.SequenceEqual(_code.Ordered))) return;
        _code = code;
        Lay();
    }

    // MARK: What it shows

    private void Fit(double width)
    {
        var wide = width >= PageRoom.Wide;
        _all.Margin = new(0, BarRoom.Depth(width), 0, 0);
        if (_wide == wide) return;
        _wide = wide;
        if (_code != null) Lay();
    }

    private void Lay()
    {
        foreach (var one in _all.Children.Where(one => one != _view && one != _find).ToArray()) _all.Children.Remove(one);
        var files = _code?.Ordered ?? [];
        if (files.Count == 0)
        {
            LetGo();
            _all.Children.Clear();
            Put(_code == null ? new EmptyPage("The code could not be read", way: ("Try Again", () => _ = Load())) : new EmptyPage(_code.Source == null ? "No files yet" : "Its files show here once it is deployed"), 0, 0, 3, rows: 2);
            return;
        }
        var column = _wide && files.Count > FunctionCode.Few;
        _names = new(_code!, column, _wide, Show) { Width = column ? Column : double.NaN };
        Put(_names, 0, column ? 0 : 1, rows: column ? 2 : 1);
        Put(Side(_code!), 0, 2);
        _view.Margin = new(_wide && !column ? 20 : 0, 0, 0, 0);
        if (_view.Parent == null) Put(_view, 1, 1, 2);
        Show(files.FirstOrDefault(one => one.Path == Opened.GetValueOrDefault(Key))?.Path ?? files[0].Path);
    }

    private void Put(FrameworkElement part, int row, int at, int columns = 1, int rows = 1)
    {
        Grid.SetRow(part, row);
        Grid.SetColumn(part, at);
        Grid.SetColumnSpan(part, columns);
        Grid.SetRowSpan(part, rows);
        _all.Children.Add(part);
    }

    private void Show(string path)
    {
        // The keys stay on the names where they chose one.
        var keyed = _names!.Keyed;
        (_names.Open, Opened[Key]) = (path, path);
        _view.Show(path, _code!.Files!.First(one => one.Path == path).Content);
        _find.Say();
        if (!keyed && _view.IsLoaded && _find.Parent == null) _view.Take();
    }

    /// <summary>Where the files come from, and what else can be done.</summary>
    private StackPanel Side(FunctionCode code)
    {
        var side = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(12, 0, _wide ? 20 : 16, 0) };
        if (_wide && code.Source is var (name, address))
        {
            var says = Text.Say(name, ink: "fg-muted");
            says.MaxWidth = 320;
            var ground = new Border { Padding = new(8, 6, 8, 6), VerticalAlignment = VerticalAlignment.Center, Child = says };
            if (address == null) side.Children.Add(ground);
            else
            {
                var way = new Button { Content = ground, CornerRadius = new(8), VerticalAlignment = VerticalAlignment.Center }.Bare().Named(name);
                ToolTipService.SetToolTip(way, "A push to the repository changes these files");
                way.PointerEntered += (_, _) => says.Foreground = Inks.Of("fg");
                way.PointerExited += (_, _) => says.Foreground = Inks.Of("fg-muted");
                way.Click += async (_, _) => await Launcher.LaunchUriAsync(address);
                side.Children.Add(way);
            }
        }
        var more = Parts.Round(Icons.Ellipsis, "More", filled: true);
        more.VerticalAlignment = VerticalAlignment.Center;
        more.Click += (_, _) =>
        {
            var menu = Parts.Menu();
            menu.Items.Add(Parts.Item("Search", Search, "Ctrl+F"));
            if (code.Source?.Address is { } repository) menu.Items.Add(Parts.Item("Open Repository", async () => await Launcher.LaunchUriAsync(repository)));
            menu.ShowAt(more, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight });
        };
        side.Children.Add(more);
        return side;
    }

    /// <summary>The shape of code, where the code will stand.</summary>
    private static StackPanel Bones()
    {
        var all = new StackPanel { Margin = new(60, 4, 20, 0) }.Named("Loading");
        foreach (var (inset, width) in new[] { (0, 224), (0, 96), (16, 288), (32, 192), (32, 320), (48, 256), (32, 40), (32, 224), (16, 40) })
        {
            all.Children.Add(new Border { Height = 21, Padding = new(inset, 0, 0, 0), Child = Parts.Bone(width, height: 9) });
        }
        return all;
    }

    // MARK: The keys

    public void Search()
    {
        if (_view.Parent == null) return;
        if (_find.Parent == null)
        {
            Put(_find, 1, 1, 2);
            _view.Room = 52;
            _ = Motion.To(_find, "Opacity", 1, "surface", from: 0);
        }
        _find.Take(_view.Marked);
    }

    /// <summary>The search is over, or what is marked is let go, before the page is left.</summary>
    /// <returns>Whether there was any of it.</returns>
    public bool LetGo()
    {
        if (_find.Parent == null) return _view.Unmark();
        _all.Children.Remove(_find);
        _view.Room = 0;
        _view.Stop();
        _view.Take();
        return true;
    }
}
