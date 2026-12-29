using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Frame;

namespace Servera.Map;

/// <summary>The page of a map. It holds the map, which takes no part in its own opacity, but in that of what holds it.</summary>
internal sealed partial class MapPage : Grid, ICards
{
    public MapPage(MapView map)
    {
        Map = map;
        Children.Add(map);
    }

    public MapView Map { get; }

    public CardPlace? Find(Guid id, UIElement on) => Map.Find(id, on);
    public void Away(IReadOnlyList<Guid> cards) => Map.Away(cards);
    public void Take(Guid id, bool seen) => Map.Take(id, seen);
}
