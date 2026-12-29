using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Servera.Core.Model;
using Servera.Look;
using Windows.Foundation;

namespace Servera.Frame;

/// <summary>Words that lead to the places of what is open, with a marker that travels to the one in view.</summary>
internal sealed partial class PlaceWords : Panel
{
    private readonly Route _route;
    private readonly Border _marker = new() { Background = Inks.Of("surface-2"), CornerRadius = new(16), Width = 0, Height = 32 };
    private readonly List<(Button Button, TextBlock Text, Action Open)> _words = [];
    private bool? _inProject;
    private int _current;
    private double _air = 12;
    private Rect _at;

    public PlaceWords(Route route)
    {
        _route = route;
        this.Named("Places");
        // Placed by its own transform, so that it can travel.
        _marker.RenderTransform = new TranslateTransform();
        Children.Add(_marker);
    }

    public int Count => _words.Count;

    /// <summary>The room around a word.</summary>
    public double Air
    {
        set
        {
            if (_air == value) return;
            _air = value;
            foreach (var word in _words) word.Text.Margin = new(value, 0, value, 0);
        }
    }

    /// <summary>Goes to the place with this number, counted from 0.</summary>
    public void Open(int number)
    {
        if (number < _words.Count) _words[number].Open();
    }

    /// <summary>The word that has the keys, counted from 0.</summary>
    public int? Taken => _words.FindIndex(word => word.Button.FocusState != FocusState.Unfocused) is >= 0 and var at ? at : null;

    public void Take(int number) => _words[number].Button.Focus(FocusState.Programmatic);

    public void Refresh()
    {
        var place = _route.Place;
        var inProject = place.Project != null;
        if (_inProject != inProject)
        {
            // Another distance brings its own in.
            _inProject = inProject;
            foreach (var word in _words) Children.Remove(word.Button);
            _words.Clear();
            if (inProject) foreach (var one in Enum.GetValues<ProjectPlace>()) Add(one.ToString(), () => _route.Go(_route.Place with { ProjectPlace = one }));
            else foreach (var one in Enum.GetValues<HomePlace>()) Add(one.ToString(), () => _route.Home(one));
            _at = default;
            _ = Motion.To(this, "Opacity", 1, "surface", from: 0);
        }
        _current = inProject ? (int)place.ProjectPlace : (int)place.Home;
        for (var i = 0; i < _words.Count; i++)
        {
            _words[i].Text.Foreground = Inks.Of(i == _current ? "fg" : "fg-muted");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(_words[i].Button, i == _current ? "Selected" : "");
        }
        InvalidateArrange();
    }

    private void Add(string label, Action open)
    {
        var text = Text.Say(label, "body", weight: FontWeights.Medium).InBar();
        (text.Margin, text.TextTrimming) = (new(_air, 0, _air, 0), TextTrimming.None);
        var button = new Button { Content = text, Height = 36, CornerRadius = new(16) }.Bare().Named(label);
        button.Click += (_, _) => open();
        _words.Add((button, text, open));
        Children.Add(button);
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (var word in _words) word.Button.Measure(new(double.PositiveInfinity, available.Height));
        _marker.Measure(new(double.PositiveInfinity, available.Height));
        return new(Math.Min(_words.Sum(word => word.Button.DesiredSize.Width), available.Width), 36);
    }

    protected override Size ArrangeOverride(Size size)
    {
        double x = 0;
        for (var i = 0; i < _words.Count; i++)
        {
            var button = _words[i].Button;
            var place = new Rect(x, 0, button.DesiredSize.Width, 36);
            button.Arrange(place);
            if (i == _current) Mark(place);
            x += place.Width;
        }
        _marker.Arrange(new(0, 2, _marker.Width, 32));
        return size;
    }

    private void Mark(Rect place)
    {
        if (place == _at) return;
        // Among other words it is there at once.
        var time = _at == default ? null : "panel";
        _at = place;
        _ = Motion.To(_marker.RenderTransform, "X", place.X, time);
        _ = Motion.To(_marker, "Width", place.Width, time);
    }
}
