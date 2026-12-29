using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core.Frame;
using Servera.Core.Model;
using Servera.Frame;
using Servera.Look;
using Windows.Foundation;

namespace Servera.Pages;

/// <summary>Projects: each as its map, seen from afar, and its name.</summary>
internal sealed partial class ProjectsPage : UserControl, ICards
{
    private readonly IReadOnlyList<ProjectTile> _tiles;

    /// <param name="held">The order they stood in when someone came to look, or none.</param>
    public ProjectsPage(Installation installation, Route route, IReadOnlyList<Guid> held)
    {
        var projects = installation.Projects.Held(held);
        Order = projects.Select(one => one.Id).ToArray();
        var tiles = new TileRows { MaxWidth = 1056 }.Named("Projects");
        _tiles = projects.Select(project => new ProjectTile(project, route)).ToArray();
        foreach (var tile in _tiles) tiles.Children.Add(tile);
        Content = new ScrollViewer { Content = tiles, HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        // A card that comes into view for the keys comes out from under the bar.
        tiles.BringIntoViewRequested += (_, e) =>
        {
            const double air = 8;
            var (card, depth) = (e.TargetRect, BarRoom.Depth(ActualWidth) + air);
            e.TargetRect = new(card.X, card.Y - depth, card.Width, card.Height + depth + air);
        };
        SizeChanged += (_, e) =>
        {
            var (width, wide) = (e.NewSize.Width, e.NewSize.Width >= BarRoom.Wide);
            var side = wide ? 32 : 20;
            tiles.Margin = new(side, BarRoom.Depth(width) + (wide ? 40 : 16), side, 48);
        };
    }

    public IReadOnlyList<Guid> Order { get; }

    public CardPlace? Find(Guid id, UIElement on) => _tiles.FirstOrDefault(one => one.Id == id)?.Place(on);

    public void Away(IReadOnlyList<Guid> cards) { foreach (var tile in _tiles) tile.Away = cards.Contains(tile.Id); }

    /// <summary>The project whose card has the keys.</summary>
    public Guid? Taken => _tiles.FirstOrDefault(one => one.Taken)?.Id;

    public void Take(Guid id, bool seen) => _tiles.FirstOrDefault(one => one.Id == id)?.Take(seen);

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
