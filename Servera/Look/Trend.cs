using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Servera.Core;
using Servera.Core.Frame;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Servera.Look;

/// <summary>
/// A figure and its line: what it is, how much now, and how it went. The line is drawn in the text's colour, without axes: its
/// shape is the point. A pointer on it puts the value and the time under it in the figure's place.
/// </summary>
internal sealed partial class Trend : UserControl
{
    private const double Tall = 56;
    private readonly string _name;
    private readonly Func<double, string> _says;
    private readonly TextBlock _label, _figure;
    private readonly Path _ground = new() { Fill = Inks.Of("fg", Ground.Pane), Opacity = 0.05 };
    private readonly Path _way = new() { Stroke = Inks.Of("fg", Ground.Pane), StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
    private readonly Path _alone = new() { Fill = Inks.Of("fg", Ground.Pane) };
    private readonly Rectangle _most = new() { Height = 1, Fill = Inks.Of("border-strong", Ground.Pane), VerticalAlignment = VerticalAlignment.Top };
    private readonly Rectangle _here = new() { Width = 1, Fill = Inks.Of("fg-subtle", Ground.Pane), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
    private readonly Grid _chart;
    private TrendLine? _line;
    private double? _limit;
    private string _now = " ";

    /// <param name="says">How a value of it is written.</param>
    public Trend(string name, Func<double, string> says)
    {
        (_name, _says) = (name, says);
        _label = Text.Say(name, "caption", "fg-muted", on: Ground.Pane).Digits();
        // As tall as the figure that comes.
        _figure = Text.Say(_now, "title", weight: FontWeights.SemiBold, on: Ground.Pane).Digits();
        _chart = new() { Height = Tall, Margin = new(0, 12, 0, 0), Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { _ground, _most, _way, _alone, _here } };
        var words = new StackPanel { Spacing = 2, Margin = new(20, 16, 20, 0), Children = { _label, _figure } };
        Content = new StackPanel { Background = Inks.Of("pane"), CornerRadius = new(DesignTokens.Corner("card")), Children = { words, _chart } };
        _chart.SizeChanged += (_, _) => Draw();
        _chart.PointerMoved += (_, e) => Point(e.GetCurrentPoint(_chart).Position.X);
        _chart.PointerExited += (_, _) => Point(null);
        _chart.PointerCanceled += (_, _) => Point(null);
        this.Named(name);
    }

    /// <param name="figure">How much now, or null where nobody can say.</param>
    /// <param name="limit">The most there can be: a hairline.</param>
    public void Show(string? figure, TrendLine line, double? limit = null)
    {
        (_line, _limit, _now) = (line, limit, figure ?? Format.Unknown);
        Draw();
        Point(null);
        var said = figure ?? "Unknown";
        AutomationProperties.SetName(this, line.Stretches.Count == 0 ? $"{_name}, {said}" : $"{_name}, {said}, up to {_says(line.Peak)}");
    }

    private void Draw()
    {
        var width = _chart.ActualWidth;
        if (_line is not { } line || width < 1) return;
        var (ground, way, alone) = (new PathGeometry(), new PathGeometry(), new GeometryGroup());
        foreach (var stretch in line.Stretches)
        {
            var points = stretch.Select(one => new Windows.Foundation.Point(line.X(one.At, width), line.Y(one.Value, Tall))).ToArray();
            if (points.Length == 1)
            {
                // The first reading of all is the figure itself: a dot of it says nothing.
                if (line.Stretches.Count > 1) alone.Children.Add(new EllipseGeometry { Center = new(Math.Clamp(points[0].X, 3, Math.Max(3, width - 3)), points[0].Y), RadiusX = 2, RadiusY = 2 });
                continue;
            }
            way.Figures.Add(Figure(points, closed: false));
            ground.Figures.Add(Figure([new(points[0].X, Tall), .. points, new(points[^1].X, Tall)], closed: true));
        }
        (_ground.Data, _way.Data, _alone.Data) = (ground, way, alone);
        _most.Visibility = _limit != null && line.Stretches.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_limit is { } most) _most.Margin = new(0, line.Y(most, Tall), 0, 0);

        static PathFigure Figure(Windows.Foundation.Point[] points, bool closed)
        {
            var line = new PolyLineSegment();
            foreach (var point in points.Skip(1)) line.Points.Add(point);
            return new() { StartPoint = points[0], IsClosed = closed, IsFilled = closed, Segments = { line } };
        }
    }

    private void Point(double? x)
    {
        var at = x is { } here ? _line?.Near(here, _chart.ActualWidth) : null;
        _here.Visibility = at == null ? Visibility.Collapsed : Visibility.Visible;
        if (at is { } reading)
        {
            _here.Margin = new(Math.Min(_line!.X(reading.At, _chart.ActualWidth), _chart.ActualWidth - 1), 0, 0, 0);
            (_label.Text, _figure.Text) = (Format.Clock(reading.At), _says(reading.Value));
        }
        else (_label.Text, _figure.Text) = (_name, _now);
    }
}
