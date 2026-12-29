using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Servera.Core.Model;
using Servera.Look;
using Windows.Foundation;

namespace Servera.Frame;

/// <summary>
/// Words that lead to the places of what is open, with a marker that travels to the one in view. Where they do not fit they
/// scroll and fade out at the edge, and the one in view is always there.
/// </summary>
internal sealed partial class PlaceWords : UserControl
{
    private const double Fades = 28;
    private readonly Route _route;
    private readonly Row _row = new();
    private readonly ScrollViewer _way = new() { HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, IsTabStop = false };
    private readonly Rectangle _before = Edge(HorizontalAlignment.Left), _after = Edge(HorizontalAlignment.Right);
    private string? _said;
    private double _air = 12;

    public PlaceWords(Route route)
    {
        _route = route;
        this.Named("Places");
        IsTabStop = false;
        _way.Content = _row;
        Content = new Grid { Children = { _way, _before, _after } };
        _way.ViewChanged += (_, _) => Fade();
        _way.SizeChanged += (_, _) => Follow(atOnce: true);
        _row.SizeChanged += (_, _) => Follow(atOnce: true);
        Dress();
    }

    public int Count => _row.Words.Count;

    /// <summary>The room around a word.</summary>
    public double Air
    {
        set
        {
            if (_air == value) return;
            _air = value;
            foreach (var word in _row.Words) word.Text.Margin = new(value, 0, value, 0);
        }
    }

    /// <summary>The page's ground, light or dark, which they fade into.</summary>
    public void Dress()
    {
        var bg = Inks.Colour("bg");
        foreach (var (edge, solid) in new[] { (_before, 0), (_after, 1) })
        {
            var stops = ((LinearGradientBrush)edge.Fill).GradientStops;
            (stops[solid].Color, stops[1 - solid].Color) = (bg, Windows.UI.Color.FromArgb(0, bg.R, bg.G, bg.B));
        }
    }

    /// <summary>Goes to the place with this number, counted from 0.</summary>
    public void Open(int number)
    {
        if (number < Count) _row.Words[number].Open();
    }

    /// <summary>The word that has the keys, counted from 0.</summary>
    public int? Taken => _row.Words.FindIndex(word => word.Button.FocusState != FocusState.Unfocused) is >= 0 and var at ? at : null;

    public void Take(int number) => _row.Words[number].Button.Focus(FocusState.Programmatic);

    /// <param name="service">What is open in the project, where that is known.</param>
    public void Refresh(ServiceBrief? service)
    {
        var place = _route.Place;
        (string Label, Action Open)[] words;
        string current;
        if (place.Service != null)
        {
            words = (service?.Places ?? []).Select(one => (one.ToString(), (Action)(() => _route.Go(_route.Place with { ServicePlace = one })))).ToArray();
            current = (service?.In(place.ServicePlace) ?? place.ServicePlace).ToString();
        }
        else if (place.Project != null)
        {
            words = Enum.GetValues<ProjectPlace>().Select(one => (one.ToString(), (Action)(() => _route.Go(_route.Place with { ProjectPlace = one })))).ToArray();
            current = place.ProjectPlace.ToString();
        }
        else
        {
            words = Enum.GetValues<HomePlace>().Select(one => (one.ToString(), (Action)(() => _route.Home(one)))).ToArray();
            current = place.Home.ToString();
        }
        var said = string.Join(' ', words.Select(one => one.Label));
        if (_said != said)
        {
            // Another distance brings its own in, and so does a neighbour that is something else.
            _said = said;
            _row.Say(words, _air);
            _ = Motion.To(this, "Opacity", 1, "surface", from: 0);
        }
        _row.Current = Array.FindIndex(words, one => one.Label == current);
        Follow(atOnce: false);
    }

    /// <summary>The word in view comes into sight.</summary>
    private void Follow(bool atOnce)
    {
        // Where it stands is known once it is laid out.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            Fade();
            if (_way.ScrollableWidth < 1) return;
            var at = _row.Marked;
            double from = _way.HorizontalOffset, room = _way.ViewportWidth;
            var to = at.Left - Fades < from ? at.Left - Fades : at.Right + Fades > from + room ? at.Right + Fades - room : from;
            to = Math.Clamp(to, 0, _way.ScrollableWidth);
            if (Math.Abs(to - from) > 0.5) _way.ChangeView(to, null, null, atOnce || !Motion.On);
        });
    }

    private void Fade()
    {
        _before.Opacity = _way.HorizontalOffset > 1 ? 1 : 0;
        _after.Opacity = _way.ScrollableWidth - _way.HorizontalOffset > 1 ? 1 : 0;
    }

    private static Rectangle Edge(HorizontalAlignment side) => new()
    {
        Width = Fades,
        HorizontalAlignment = side,
        IsHitTestVisible = false,
        Opacity = 0,
        Fill = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0), GradientStops = { new() { Offset = 0 }, new() { Offset = 1 } } },
    };

    private sealed partial class Row : Panel
    {
        private readonly Border _marker = new() { Background = Inks.Of("surface-2"), CornerRadius = new(16), Width = 0, Height = 32 };

        public Row()
        {
            // Placed by its own transform, so that it can travel.
            _marker.RenderTransform = new TranslateTransform();
            Children.Add(_marker);
        }

        public List<(Button Button, TextBlock Text, Action Open)> Words { get; } = [];

        /// <summary>Where the word in view stands.</summary>
        public Rect Marked { get; private set; }

        public int Current
        {
            get;
            set
            {
                field = value;
                for (var i = 0; i < Words.Count; i++)
                {
                    Words[i].Text.Foreground = Inks.Of(i == value ? "fg" : "fg-muted");
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(Words[i].Button, i == value ? "Selected" : "");
                }
                InvalidateArrange();
            }
        }

        public void Say((string Label, Action Open)[] words, double air)
        {
            foreach (var word in Words) Children.Remove(word.Button);
            Words.Clear();
            foreach (var (label, open) in words)
            {
                var text = Text.Say(label, "body", weight: FontWeights.Medium).InBar();
                (text.Margin, text.TextTrimming) = (new(air, 0, air, 0), TextTrimming.None);
                var button = new Button { Content = text, Height = 36, CornerRadius = new(16) }.Bare().Named(label);
                button.Click += (_, _) => open();
                Words.Add((button, text, open));
                Children.Add(button);
            }
            Marked = default;
        }

        protected override Size MeasureOverride(Size available)
        {
            foreach (var child in Children) child.Measure(new(double.PositiveInfinity, available.Height));
            return new(Words.Sum(word => word.Button.DesiredSize.Width), 36);
        }

        protected override Size ArrangeOverride(Size size)
        {
            double x = 0;
            for (var i = 0; i < Words.Count; i++)
            {
                var button = Words[i].Button;
                var place = new Rect(x, 0, button.DesiredSize.Width, 36);
                button.Arrange(place);
                if (i == Current) Mark(place);
                x += place.Width;
            }
            _marker.Arrange(new(0, 2, _marker.Width, 32));
            return size;
        }

        private void Mark(Rect place)
        {
            if (place == Marked) return;
            // Among other words it is there at once.
            var time = Marked == default ? null : "panel";
            Marked = place;
            _ = Motion.To(_marker.RenderTransform, "X", place.X, time);
            _ = Motion.To(_marker, "Width", place.Width, time);
        }
    }
}
