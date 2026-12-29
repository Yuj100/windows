using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core.Frame;
using Servera.Core.Model;
using Servera.Look;
using Windows.Foundation;

namespace Servera.Pages;

/// <summary>Projects: each as its map, seen from afar, and its name.</summary>
internal sealed partial class ProjectsPage : UserControl
{
    /// <param name="held">The order they stood in when someone came to look, or none.</param>
    public ProjectsPage(Installation installation, Route route, IReadOnlyList<Guid> held)
    {
        var projects = installation.Projects.Held(held);
        Order = projects.Select(one => one.Id).ToArray();
        var tiles = new TileRows { MaxWidth = 1056, Margin = new(32, BarRoom.Height + 40, 32, 48) }.Named("Projects");
        foreach (var project in projects) tiles.Children.Add(new ProjectTile(project, route));
        Content = new ScrollViewer { Content = tiles, HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    public IReadOnlyList<Guid> Order { get; }

    private sealed partial class TileRows : Panel
    {
        protected override Size MeasureOverride(Size available)
        {
            var tiles = Tiles.Of(Children.Count, available.Width);
            foreach (var child in Children) child.Measure(new(tiles.Width, double.PositiveInfinity));
            var rows = Children.Chunk(tiles.Columns).Select(row => row.Max(child => child.DesiredSize.Height)).ToList();
            return new(available.Width, rows.Sum() + Tiles.Down * Math.Max(0, rows.Count - 1));
        }

        protected override Size ArrangeOverride(Size size)
        {
            var tiles = Tiles.Of(Children.Count, size.Width);
            double y = 0;
            foreach (var row in Children.Chunk(tiles.Columns))
            {
                var height = row.Max(child => child.DesiredSize.Height);
                for (var i = 0; i < row.Length; i++) row[i].Arrange(new(tiles.Left + i * (tiles.Width + Tiles.Gap), y, tiles.Width, height));
                y += height + Tiles.Down;
            }
            return size;
        }
    }
}
