using Servera.Core.Model;

namespace Servera.Core.Map;

/// <summary>What is on the map: the cards, where each stands, and the lines between them.</summary>
public sealed class MapScene
{
    public sealed record Card(CardFace Face, MapBox Box);
    public sealed record Link(Guid From, Guid To, MapLine Way);

    public IReadOnlyList<Card> Cards { get; }
    public IReadOnlyList<Link> Links { get; }
    public MapBox Bounds { get; }

    /// <param name="pulses">For each service, the requests it answered in each minute of the last hour.</param>
    public MapScene(Canvas canvas, IReadOnlyDictionary<Guid, IReadOnlyList<double>>? pulses = null)
    {
        var boxes = MapLayout.Boxes([.. canvas.Services.Select(item => new MapLayout.Item(item.Service.Id, item.Service.CanvasX ?? 0, item.Service.CanvasY ?? 0, item.Volumes is { Count: > 0 }))]);
        Cards = [.. canvas.Services.Select(item => new Card(CardFace.Of(item, pulses?.GetValueOrDefault(item.Service.Id)), boxes[item.Service.Id]))];
        Links = [.. (canvas.Connections ?? []).Where(line => boxes.ContainsKey(line.From) && boxes.ContainsKey(line.To)).Select(line => new Link(line.From, line.To, new MapLine(boxes[line.From], boxes[line.To], 4)))];
        Bounds = MapLayout.Bounds(boxes.Values);
    }

    public Card? Of(Guid id) => Cards.FirstOrDefault(card => card.Face.Id == id);

    /// <summary>The next card that way, for the arrow keys: the closest one, and rather straight on than aside.</summary>
    /// <param name="x">1 to the right, -1 to the left.</param>
    /// <param name="y">1 down, -1 up.</param>
    public Card? Beside(Card from, int x, int y)
    {
        return Cards.Where(card => On(card) > 1).MinBy(card => On(card) + 2 * Aside(card));

        double On(Card card) => (card.Box.MidX - from.Box.MidX) * x + (card.Box.MidY - from.Box.MidY) * y;
        double Aside(Card card) => Math.Abs((card.Box.MidX - from.Box.MidX) * y) + Math.Abs((card.Box.MidY - from.Box.MidY) * x);
    }

    /// <summary>The card at a point of the world.</summary>
    public Card? Hit(MapPoint p) => Cards.LastOrDefault(card => card.Box.Contains(p));

    /// <summary>
    /// The requests of each service, from <c>GET /projects/{id}/observability</c>. The minute still running holds part of its
    /// requests: it would always look like a drop.
    /// </summary>
    public static Dictionary<Guid, IReadOnlyList<double>> Pulses(Observed? observed)
    {
        var pulses = new Dictionary<Guid, IReadOnlyList<double>>();
        foreach (var line in observed?.Series ?? [])
        {
            double[] values = [.. (line.Values ?? []).SkipLast(1).Select(value => value ?? 0)];
            if (values.Length > 1 && values.Any(value => value > 0) && Guid.TryParse(line.Id, out var id)) pulses[id] = values;
        }
        return pulses;
    }

    /// <summary>The top of the pale shape along a card's foot, from 0 to 1 at even steps: three minutes to a point.</summary>
    public static double[] Smooth(IReadOnlyList<double> pulse)
    {
        double[] smooth = [.. pulse.Select((value, i) => (pulse[Math.Max(0, i - 1)] + value + pulse[Math.Min(pulse.Count - 1, i + 1)]) / 3)];
        var peak = smooth.DefaultIfEmpty().Max();
        return peak > 0 ? [.. smooth.Select(value => value / peak)] : [];
    }
}
