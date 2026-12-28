namespace Servera.Core.Map;

/// <summary>Where a project's cards stand, the same as in the dashboard (<c>canvasLayout.ts</c>) and the Mac app.</summary>
public static class MapLayout
{
    public const double CardWidth = 280;
    public const double CardHeight = 80;
    /// <summary>A card with its volume under it.</summary>
    public const double WithVolume = 113;
    /// <summary>The dots of the map; cards move from one to the next.</summary>
    public const double Dot = 20;
    private const double Across = 360;
    private const double Down = 180;

    public readonly record struct Item(Guid Id, double X, double Y, bool Volume)
    {
        public double Height => Volume ? WithVolume : CardHeight;
    }

    /// <summary>
    /// Services that were never placed share a spot (a project made by a script puts them all at the same one): they are
    /// spread on a grid, on the screen only, until someone moves a card.
    /// </summary>
    public static Dictionary<Guid, MapPoint> Positions(IReadOnlyList<Item> items)
    {
        var placed = new List<(Guid Id, MapPoint At)>();
        var taken = new HashSet<(long, long)>();
        var slot = 0;
        foreach (var item in items)
        {
            var p = new MapPoint(item.X, item.Y);
            while (!taken.Add(Spot(p)))
            {
                p = new MapPoint(slot % 4 * Across, slot / 4 * Down);
                slot++;
            }
            placed.Add((item.Id, p));
        }
        return Apart(placed);
    }

    public static Dictionary<Guid, MapBox> Boxes(IReadOnlyList<Item> items)
    {
        var at = Positions(items);
        return items.DistinctBy(item => item.Id).ToDictionary(item => item.Id, item => new MapBox(at[item.Id].X, at[item.Id].Y, CardWidth, item.Height));
    }

    public static MapBox Bounds(IEnumerable<MapBox> boxes)
    {
        MapBox? all = null;
        foreach (var box in boxes) all = all?.Union(box) ?? box;
        return all ?? default;
    }

    private static (long, long) Spot(MapPoint p) =>
        ((long)Math.Round(p.X, MidpointRounding.AwayFromZero), (long)Math.Round(p.Y, MidpointRounding.AwayFromZero));

    /// <summary>Whether two cards, whatever hangs under them, would have less than a dot between them.</summary>
    private static bool Collide(MapPoint a, MapPoint b) => Math.Abs(a.X - b.X) < CardWidth + Dot && Math.Abs(a.Y - b.Y) < WithVolume + Dot;

    /// <summary>Cards placed by hand when they were narrower can overlap now: the lower one moves down.</summary>
    private static Dictionary<Guid, MapPoint> Apart(List<(Guid Id, MapPoint At)> placed)
    {
        var done = new Dictionary<Guid, MapPoint>();
        foreach (var (id, at) in placed.OrderBy(one => one.At.Y).ThenBy(one => one.At.X))
        {
            var p = at;
            for (var tries = 0; tries < 50 && done.Values.Any(other => Collide(other, p)); tries++) p = p with { Y = p.Y + Dot };
            done[id] = p;
        }
        return done;
    }
}
