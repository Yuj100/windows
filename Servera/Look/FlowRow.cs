using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Servera.Look;

/// <summary>Things beside each other, going on under each other where the line ends.</summary>
internal sealed partial class FlowRow(double spacing = 0, double lines = 0) : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in Children) child.Measure(new(available.Width, double.PositiveInfinity));
        return Places(available.Width).Size;
    }

    protected override Size ArrangeOverride(Size size)
    {
        foreach (var (child, at) in Children.Zip(Places(size.Width).Places)) child.Arrange(new(at, child.DesiredSize));
        return size;
    }

    private (Size Size, Point[] Places) Places(double width)
    {
        var places = new Point[Children.Count];
        double x = 0, y = 0, tall = 0, widest = 0;
        for (var i = 0; i < places.Length; i++)
        {
            var size = Children[i].DesiredSize;
            // Its own width comes back rounded to the pixel: less than that is no reason for another line.
            if (x > 0 && x + size.Width > width + 1) (x, y, tall) = (0, y + tall + lines, 0);
            places[i] = new(x, y);
            x += size.Width + spacing;
            tall = Math.Max(tall, size.Height);
            widest = Math.Max(widest, x - spacing);
        }
        return (new(widest, y + tall), places);
    }
}
