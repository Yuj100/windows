using Servera.Core.Model;

namespace Servera.Core.Map;

/// <summary>
/// A project seen from afar: its services where they stand on its map, and the lines between them. It is the map's own
/// picture made small, with everything on whole points, so that small cards stay sharp.
/// </summary>
public sealed class SmallMap
{
    /// <summary>One service does not fill the card: this is the largest one gets.</summary>
    private const double Largest = 0.4;

    public sealed record Node(ServicePreview Service, MapBox Box, NodeSizes Sizes)
    {
        public CardMark Mark { get; } = CardFace.MarkOf(Service.Kind, Service.Template, Service.Icon, Service.SourceType, Service.Image);
        public bool Off { get; } = Service.Word == Words.Service("none") || Service.Word == Words.Service("stopped");
    }

    public IReadOnlyList<Node> Nodes { get; }
    /// <summary>The corners of each line, from the service that is used.</summary>
    public IReadOnlyList<IReadOnlyList<MapPoint>> Lines { get; }

    public SmallMap(IReadOnlyList<ServicePreview> services, IReadOnlyList<Connection> connections, double width, double height)
    {
        var boxes = MapLayout.Boxes([.. services.Select(one => new MapLayout.Item(one.Id, one.CanvasX ?? 0, one.CanvasY ?? 0, one.Volume == true))]);
        var all = MapLayout.Bounds(boxes.Values);
        if (services.Count == 0 || width <= 0 || height <= 0) { (Nodes, Lines) = ([], []); return; }
        var scale = Math.Min(Largest, Math.Min((width - 2 * Room(width)) / all.Width, (height - 2 * Room(height)) / all.Height));
        double dx = (width - all.Width * scale) / 2, dy = (height - all.Height * scale) / 2;
        Nodes = [.. services.DistinctBy(one => one.Id).Select(one =>
        {
            var box = boxes[one.Id];
            var small = new MapBox(X(box.X), Y(box.Y), Whole(box.Width * scale), Whole(box.Height * scale));
            return new Node(one, small, new NodeSizes(small.Width, small.Height, one.Volume == true));
        })];
        Lines = [.. connections.Where(one => boxes.ContainsKey(one.From) && boxes.ContainsKey(one.To)).Select(one => Way(new MapLine(boxes[one.From], boxes[one.To], 0)))];

        double X(double v) => Whole(dx + (v - all.X) * scale);
        double Y(double v) => Whole(dy + (v - all.Y) * scale);
        // A line of one point lies in the middle of it.
        IReadOnlyList<MapPoint> Way(MapLine line)
        {
            MapPoint from = new(X(line.From.X) + 0.5, Y(line.From.Y) + 0.5), to = new(X(line.To.X) + 0.5, Y(line.To.Y) + 0.5);
            var bend = (line.Across ? X(line.Bend) : Y(line.Bend)) + 0.5;
            if (line.Across && from.Y != to.Y) return [to, new(bend, to.Y), new(bend, from.Y), from];
            if (!line.Across && from.X != to.X) return [to, new(to.X, bend), new(from.X, bend), from];
            return [to, from];
        }
    }

    private static double Room(double side) => Math.Min(24, side * 0.12);
    private static double Whole(double v) => Math.Round(v, MidpointRounding.AwayFromZero);
}

/// <summary>What fits on a small card: its mark, and its name where there is room for all of it.</summary>
/// <param name="Face">The height above the volume, where the map has the name.</param>
/// <param name="Beside">The mark's size beside a name.</param>
/// <param name="Alone">Its size without one.</param>
public readonly record struct NodeSizes(double Width, double Face, double Beside, double Alone, double Corner)
{
    /// <summary>The largest and the smallest a name is written.</summary>
    public static IReadOnlyList<double> Types { get; } = [11, 9.5];

    public NodeSizes(double width, double height, bool volume) : this(width, 0, 0, 0, Math.Clamp(height * 0.24, 5, 9))
    {
        Face = volume ? Math.Round(height * MapLayout.CardHeight / MapLayout.WithVolume, MidpointRounding.AwayFromZero) : height;
        Beside = Math.Min(Math.Clamp(width * 0.15, 12, 16), Face * 0.68);
        Alone = Math.Min(20, Math.Min(width * 0.6, Face * 0.68));
    }

    /// <summary>
    /// The size the name is written at, or null where it has no room: "postg…" says less than the mark alone. Below 46 even
    /// the shortest name crowds its mark, and would be the only one on its map.
    /// </summary>
    /// <param name="wide">How wide the name is at each of the <see cref="Types"/>.</param>
    public double? Type(IReadOnlyList<double> wide)
    {
        if (Width < 46) return null;
        for (var i = 0; i < Types.Count; i++) { if (Width >= Beside + Types[i] / 2 + wide[i] + 10) return Types[i]; }
        return null;
    }
}
