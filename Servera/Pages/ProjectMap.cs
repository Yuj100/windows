using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Servera.Core;
using Servera.Core.Map;
using Servera.Core.Model;
using Servera.Look;
using Servera.Map;
using Windows.Foundation;
using Canvas = Microsoft.UI.Xaml.Controls.Canvas;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Servera.Pages;

/// <summary>A project's map on its card. Its lines run while the pointer is on it.</summary>
internal sealed partial class ProjectMap : Canvas
{
    private const Ground On = Ground.Pane;
    private readonly ProjectSummary _project;
    private readonly Path _lines = new() { Stroke = Inks.Of("edge", On), StrokeThickness = 1, StrokeDashArray = [3, 3] };
    private readonly Storyboard _run;
    private bool _lively;

    public ProjectMap(ProjectSummary project)
    {
        _project = project;
        // One dash and one gap in each 0.9 seconds, towards the service that is used.
        _run = Motion.Story(_lines, "StrokeDashOffset", new DoubleAnimation { From = 0, To = -6, Duration = TimeSpan.FromSeconds(0.9), RepeatBehavior = RepeatBehavior.Forever, EnableDependentAnimation = true });
        SizeChanged += (_, e) => Draw(e.NewSize.Width, e.NewSize.Height);
        Unloaded += (_, _) => _run.Stop();
    }

    public bool Lively
    {
        get => _lively;
        set
        {
            _lively = value;
            _lines.Stroke = Inks.Of(value ? "fg-subtle" : "edge", On);
            if (value && Motion.On) _run.Begin(); else _run.Stop();
        }
    }

    private void Draw(double width, double height)
    {
        Children.Clear();
        var map = new SmallMap(_project.Preview ?? [], _project.Connections ?? [], width, height);
        if (map.Nodes.Count == 0) { Empty(width, height); return; }
        _lines.Data = Ways(map.Lines);
        Children.Add(_lines);
        foreach (var node in map.Nodes) Put(Card(node), node.Box.X, node.Box.Y);
    }

    /// <summary>Where the first service will stand.</summary>
    private void Empty(double width, double height)
    {
        var plus = Icons.Drawn(Icons.Plus, 16, Inks.Of("fg-subtle", On));
        var room = new Grid { Width = 116, Height = 50, Children = { new Rectangle { RadiusX = 9, RadiusY = 9, Stroke = Inks.Of("border-strong", On), StrokeDashArray = [4, 4] }, plus } };
        Put(room, Math.Round((width - 116) / 2), Math.Round((height - 50) / 2));
    }

    private void Put(UIElement part, double x, double y)
    {
        SetLeft(part, x);
        SetTop(part, y);
        Children.Add(part);
    }

    /// <summary>The lines, with their corners rounded.</summary>
    private static PathGeometry Ways(IReadOnlyList<IReadOnlyList<MapPoint>> lines)
    {
        var all = new PathGeometry();
        foreach (var line in lines)
        {
            var way = new PathFigure { StartPoint = Of(line[0]), IsFilled = false };
            for (var i = 1; i < line.Count - 1; i++)
            {
                MapPoint before = line[i - 1], corner = line[i], after = line[i + 1];
                var r = Math.Min(4, Math.Min(Long(before, corner), Long(corner, after)) / 2);
                way.Segments.Add(new LineSegment { Point = Toward(corner, before, r) });
                way.Segments.Add(new QuadraticBezierSegment { Point1 = Of(corner), Point2 = Toward(corner, after, r) });
            }
            way.Segments.Add(new LineSegment { Point = Of(line[^1]) });
            all.Figures.Add(way);
        }
        return all;

        static Point Of(MapPoint p) => new(p.X, p.Y);
        static double Long(MapPoint a, MapPoint b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
        static Point Toward(MapPoint from, MapPoint to, double r) => Long(from, to) is var all and > 0 ? new(from.X + (to.X - from.X) / all * r, from.Y + (to.Y - from.Y) / all * r) : Of(from);
    }

    /// <summary>One service: its mark, its name where all of it fits, and an edge in a colour only when it is down or on its way.</summary>
    private static Grid Card(SmallMap.Node node)
    {
        var (service, sizes, word) = (node.Service, node.Sizes, node.Service.Word);
        double[] wide = [.. NodeSizes.Types.Select(type => Written(service.Name, type).Wide)];
        var type = sizes.Type(wide);
        var mark = Marks.Shown(node.Mark, type == null ? sizes.Alone : sizes.Beside, On);
        mark.Opacity = node.Off ? 0.5 : 1;
        var face = new StackPanel { Orientation = Orientation.Horizontal, Spacing = (type ?? 0) / 2, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { mark } };
        if (type is { } size)
        {
            var name = Written(service.Name, size).Text;
            name.Foreground = Inks.Of(node.Off ? "fg-subtle" : "fg", On);
            face.Children.Add(name);
        }

        var inside = new Grid { RowDefinitions = { new() { Height = new(sizes.Face) }, new() { Height = new(1, GridUnitType.Star) } }, Children = { face } };
        if (service.Volume == true)
        {
            var line = Parts.Hairline(On);
            line.VerticalAlignment = VerticalAlignment.Top;
            var volume = new Grid { Background = Inks.Of("surface-2", On), Children = { line } };
            Grid.SetRow(volume, 1);
            inside.Children.Add(volume);
        }
        var edge = word.Tone switch { Tone.Danger => "danger", Tone.Warning when word.Busy => "warning", _ => null };
        var corner = new CornerRadius(sizes.Corner);
        return new Grid
        {
            Width = sizes.Width,
            Height = node.Box.Height,
            Children =
            {
                Lift(sizes.Width, node.Box.Height, sizes.Corner),
                new Border { CornerRadius = corner, Background = Inks.Of("surface", On), Child = inside },
                new Border { CornerRadius = corner, BorderThickness = new(1), BorderBrush = Inks.Of(edge ?? "border-strong", On), Opacity = edge == null ? 1 : 0.65 },
            },
        };
    }

    private static (TextBlock Text, double Wide) Written(string name, double size)
    {
        var text = Text.Say(name, "caption", weight: FontWeights.Medium, on: On);
        (text.FontSize, text.IsTextScaleFactorEnabled, text.TextTrimming) = (size, false, TextTrimming.None);
        text.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        return (text, Math.Ceiling(text.DesiredSize.Width));
    }

    /// <summary>What lifts a card off the ground a little.</summary>
    private static Grid Lift(double width, double height, double corner)
    {
        var shape = new Rectangle { Width = width, Height = height, RadiusX = corner, RadiusY = corner, Fill = new SolidColorBrush(Colors.Black) };
        // The shape gives the shadow its form and is itself behind the card.
        var under = new Border();
        under.Loaded += (_, _) =>
        {
            var compositor = ElementCompositionPreview.GetElementVisual(under).Compositor;
            var shadow = compositor.CreateDropShadow();
            (shadow.Color, shadow.Opacity, shadow.BlurRadius, shadow.Offset, shadow.Mask) = (Colors.Black, 0.1f, 6, new Vector3(0, 2, 0), shape.GetAlphaMask());
            var visual = compositor.CreateSpriteVisual();
            (visual.Size, visual.Shadow) = (new((float)width, (float)height), shadow);
            ElementCompositionPreview.SetElementChildVisual(under, visual);
        };
        shape.Opacity = 0;
        return new Grid { Children = { shape, under } };
    }
}
