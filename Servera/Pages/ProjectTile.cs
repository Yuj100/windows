using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Servera.Core;
using Servera.Core.Frame;
using Servera.Core.Model;
using Servera.Frame;
using Servera.Look;
using Windows.Foundation;

namespace Servera.Pages;

/// <summary>
/// A project as its map shows it, from afar. Under it its name and its dot, and words only when there is something to say.
/// </summary>
internal sealed partial class ProjectTile : Panel
{
    private const double FootHeight = 44;
    private readonly ProjectSummary _project;
    private readonly CardFace _face;
    private readonly Button _card;
    private readonly Grid _foot;
    private readonly ScaleTransform _size = new();

    public ProjectTile(ProjectSummary project, Route route)
    {
        _project = project;
        _face = new(project);
        var note = ProjectNote.Of(project);
        _card = new Button
        {
            CornerRadius = _face.CornerRadius,
            Content = _face,
            RenderTransform = _size,
            RenderTransformOrigin = new(0.5, 0.5),
        }.Bare().Named($"{project.Name}, {note.Whole}");
        _card.Click += (_, _) => route.Open(project.Id);
        _foot = Foot(project, note);
        _foot.Tapped += (_, _) => route.Open(project.Id);
        Children.Add(_card);
        Children.Add(_foot);
        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

        PointerEntered += (_, _) => _face.Near(true);
        PointerExited += (_, _) => _face.Near(false);
        PointerCanceled += (_, _) => _face.Near(false);
        // A card gives a little under the finger.
        _card.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => Press(0.985)), true);
        _card.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => Press(1)), true);
        _card.PointerCaptureLost += (_, _) => Press(1);
    }

    public Guid Id => _project.Id;

    public bool Taken => _card.FocusState != FocusState.Unfocused;

    public void Take(bool seen)
    {
        _card.Focus(FocusState.Programmatic);
        if (seen) _card.StartBringIntoView(new() { AnimationDesired = false });
    }

    /// <summary>Its page is on the way out of it or back, and is the card for so long.</summary>
    public bool Away { set => _card.Opacity = value ? 0 : 1; }

    /// <summary>Where the card is at rest, whatever a finger does to it.</summary>
    public CardPlace Place(UIElement on)
    {
        var at = TransformToVisual(on).TransformPoint(default);
        return new(new(at.X, at.Y, ActualWidth, Math.Round(ActualWidth / Tiles.Shape)), _face.CornerRadius.TopLeft, "pane", () => _face.Again());
    }

    /// <summary>What is on the card: the map, and an edge while the pointer is there.</summary>
    private sealed partial class CardFace : Grid
    {
        private readonly ProjectSummary _project;
        private readonly ProjectMap _map;
        private readonly Border _edge;
        private bool _near;

        public CardFace(ProjectSummary project)
        {
            _project = project;
            _map = new(project);
            CornerRadius = new(DesignTokens.Corner("card"));
            Background = Inks.Of("pane");
            _edge = new() { CornerRadius = CornerRadius, BorderThickness = new(1.5), BorderBrush = Inks.Of("border-strong"), Opacity = 0, IsHitTestVisible = false };
            Children.Add(_map);
            Children.Add(_edge);
        }

        public void Near(bool on, bool atOnce = false)
        {
            _near = _map.Lively = on;
            _ = Motion.To(_edge, "Opacity", on ? 1 : 0, atOnce ? null : "surface");
        }

        /// <summary>The same once more.</summary>
        public CardFace Again()
        {
            var again = new CardFace(_project);
            if (_near) again.Near(true, atOnce: true);
            return again;
        }
    }

    private void Press(double to)
    {
        _ = Motion.To(_size, "ScaleX", to, "press");
        _ = Motion.To(_size, "ScaleY", to, "press");
    }

    private static Grid Foot(ProjectSummary project, ProjectNote note)
    {
        var foot = new Grid
        {
            Padding = new(4, 6, 4, 0),
            ColumnSpacing = 8,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } },
        };
        var name = Text.Say(project.Name, "lead", weight: FontWeights.SemiBold);
        var dot = Parts.Dot(note.Tone, note.Busy);
        Grid.SetColumn(dot, 3);
        foot.Children.Add(name);
        foot.Children.Add(dot);
        if (project.Favorite == true)
        {
            var star = Icons.Drawn(Icons.Star, 14, Inks.Of("fg"), filled: true);
            Grid.SetColumn(star, 1);
            foot.Children.Add(star);
        }
        TextBlock? words = null;
        if (note.Text != null)
        {
            words = Text.Say(note.Text, "caption", Inks.Words(note.Tone));
            words.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(words, 2);
            foot.Children.Add(words);
        }
        // The name has the room, and the word leaves first.
        foot.SizeChanged += (_, e) =>
        {
            var room = e.NewSize.Width - 8 - dot.Width - 8 - (project.Favorite == true ? 14 + 8 : 0);
            name.MaxWidth = Math.Max(0, room - 8);
            if (words == null) return;
            Size all = new(double.PositiveInfinity, double.PositiveInfinity);
            words.Visibility = Visibility.Visible;
            words.Measure(all);
            name.Measure(all);
            words.Visibility = name.DesiredSize.Width + 8 + words.DesiredSize.Width <= room - 8 ? Visibility.Visible : Visibility.Collapsed;
        };
        if (note.Text != null) ToolTipService.SetToolTip(foot, note.Whole);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(foot, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return foot;
    }

    protected override Size MeasureOverride(Size available)
    {
        var card = Math.Round(available.Width / Tiles.Shape);
        _card.Measure(new(available.Width, card));
        _foot.Measure(new(available.Width, double.PositiveInfinity));
        return new(available.Width, card + Math.Max(FootHeight, _foot.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var card = Math.Round(size.Width / Tiles.Shape);
        _card.Arrange(new(0, 0, size.Width, card));
        _foot.Arrange(new(0, card, size.Width, size.Height - card));
        return size;
    }
}
