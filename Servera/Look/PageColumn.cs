using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core.Frame;

namespace Servera.Look;

/// <summary>A page that is read from its top: its content in the middle, never wider than it reads well. It goes under the bar.</summary>
internal sealed partial class PageColumn : UserControl
{
    /// <summary>A column to read, and more for what stands side by side.</summary>
    public const double Narrow = 656, Wide = 1056;

    public PageColumn(FrameworkElement content, double most = Narrow)
    {
        content.MaxWidth = most;
        // It stands in the middle however wide its words are.
        Content = new ScrollViewer { Content = new Grid { Children = { content } }, HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        // What comes into view for the keys comes out from under the bar.
        content.BringIntoViewRequested += (_, e) =>
        {
            const double air = 8;
            var (part, depth) = (e.TargetRect, BarRoom.Depth(ActualWidth) + air);
            e.TargetRect = new(part.X, part.Y - depth, part.Width, part.Height + depth + air);
        };
        SizeChanged += (_, e) =>
        {
            var (width, wide) = (e.NewSize.Width, e.NewSize.Width >= PageRoom.Wide);
            var side = wide ? 32 : 20;
            content.Margin = new(side, BarRoom.Depth(width) + (wide ? 40 : 16), side, 48);
        };
    }
}
