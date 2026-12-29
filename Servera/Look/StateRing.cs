using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Servera.Core;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Servera.Look;

/// <summary>
/// How a deployment is, in one sign: the amber light that goes around its card on the map goes around here; live closes the ring in
/// green and draws the check; a failure stops where it was and turns red, and what was held back stops there in amber.
/// </summary>
internal sealed partial class StateRing : Grid
{
    /// <summary>How large it is, and how far it is around, in strokes of its own width.</summary>
    public const double Size = 28;
    private const double Stroke = 2, Around = Math.PI * (Size - Stroke) / Stroke, Tick = 22;
    private readonly Ellipse _arc = Ring("fg-subtle");
    private readonly Viewbox _check;
    private readonly Path _tick;
    private readonly Canvas _light;
    private readonly Storyboard _turning;
    private (bool Busy, double? Reach)? _is;

    public StateRing()
    {
        // From the top, the way a clock goes.
        (_arc.RenderTransformOrigin, _arc.RenderTransform) = (new(0.5, 0.5), new RotateTransform { Angle = -90 });
        (_arc.StrokeDashArray, _arc.StrokeDashCap) = ([Around, Around], PenLineCap.Round);
        _tick = new()
        {
            Data = new PathGeometry { Figures = { new() { StartPoint = new(4, 12), Segments = { new LineSegment { Point = new(9, 17) }, new LineSegment { Point = new(20, 6) } } } } },
            Stroke = Inks.Of("success"),
            StrokeThickness = 2.4,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        _check = new() { Width = 15, Height = 15, Child = new Canvas { Width = 24, Height = 24, Children = { _tick } } };
        (_light, _turning) = Light();
        foreach (var part in new UIElement[] { Ring("border"), _light, _arc, _check }) Children.Add(part);
        IsHitTestVisible = false;
        // What never ends goes on without its ring too, and costs as much.
        Loaded += (_, _) => Turn();
        Unloaded += (_, _) => _turning.Stop();
    }

    /// <param name="reach">How far around it is, 0 to 1; null while there is no end in sight.</param>
    public void Show(Tone tone, bool busy, double? reach)
    {
        _arc.Stroke = Inks.Of(Inks.Dot(tone));
        _check.Visibility = tone == Tone.Success ? Visibility.Visible : Visibility.Collapsed;
        if (_is == (busy, reach)) return;
        // It is drawn for whoever saw it happen, not each time an old deployment is opened.
        var seen = _is is { Busy: true };
        _is = (busy, reach);
        _arc.Visibility = reach > 0 ? Visibility.Visible : Visibility.Collapsed;
        _ = Motion.To(_arc, "StrokeDashOffset", Around * (1 - (reach ?? 0)), seen ? "travel" : null);
        if (seen && tone == Tone.Success && Motion.On)
        {
            _tick.StrokeDashArray = [Tick / _tick.StrokeThickness, Tick];
            _ = Motion.To(_tick, "StrokeDashOffset", 0, "panel", from: Tick / _tick.StrokeThickness);
        }
        Turn();
    }

    private void Turn()
    {
        var turns = _is is { Busy: true, Reach: null };
        _light.Visibility = turns ? Visibility.Visible : Visibility.Collapsed;
        if (turns && IsLoaded && Motion.On) _turning.Begin(); else _turning.Stop();
    }

    private static Ellipse Ring(string ink) => new() { Width = Size, Height = Size, Stroke = Inks.Of(ink), StrokeThickness = Stroke };

    /// <summary>A light that is strongest a third around and fades to both sides, in short pieces that each have one strength.</summary>
    private static (Canvas Light, Storyboard Turning) Light()
    {
        const int pieces = 40;
        const double far = 0.45, strongest = 0.3, r = (Size - Stroke) / 2;
        var light = new Canvas { Width = Size, Height = Size, RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new RotateTransform() };
        for (var i = 0; i < pieces; i++)
        {
            var at = far * (i + 0.5) / pieces;
            light.Children.Add(new Path
            {
                Data = new PathGeometry { Figures = { new() { StartPoint = On(i), Segments = { new ArcSegment { Point = On(i + 1.2), Size = new(r, r), SweepDirection = SweepDirection.Clockwise } } } } },
                Stroke = Inks.Of("warning"),
                StrokeThickness = Stroke,
                Opacity = at < strongest ? at / strongest : (far - at) / (far - strongest),
            });
        }
        var turning = Motion.Story(light.RenderTransform, "Angle", new DoubleAnimation { From = 0, To = 360, Duration = TimeSpan.FromSeconds(1.8), RepeatBehavior = RepeatBehavior.Forever });
        return (light, turning);

        static Windows.Foundation.Point On(double piece)
        {
            var angle = 2 * Math.PI * far * piece / pieces;
            return new(Size / 2 + r * Math.Cos(angle), Size / 2 + r * Math.Sin(angle));
        }
    }
}
