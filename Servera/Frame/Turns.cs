using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Look;

namespace Servera.Frame;

/// <summary>One page after the other, in the same place: the next one comes in over the one before.</summary>
internal sealed partial class Turns : Grid
{
    public FrameworkElement? Page => Children.LastOrDefault() as FrameworkElement;

    /// <param name="fades">Without, it is there at once.</param>
    public async void Turn(FrameworkElement page, bool fades)
    {
        // It may be on its way out still.
        Children.Remove(page);
        var gone = Children.OfType<FrameworkElement>().ToList();
        (page.Opacity, page.IsHitTestVisible) = (fades ? 0 : 1, true);
        Children.Add(page);
        if (fades)
        {
            foreach (var old in gone) { old.IsHitTestVisible = false; _ = Motion.To(old, "Opacity", 0, "surface"); }
            await Motion.To(page, "Opacity", 1, "surface");
        }
        foreach (var old in gone) { if (old != Page) Children.Remove(old); }
    }
}
