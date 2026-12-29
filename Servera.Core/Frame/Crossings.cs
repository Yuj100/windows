using Servera.Core.Map;

namespace Servera.Core.Frame;

/// <summary>One page on its way out of its card, there, or on its way back.</summary>
public sealed class Crossing
{
    /// <summary>What it is the page of.</summary>
    public required Guid Shows { get; set; }
    /// <summary>Whose card it grew out of, or goes back into.</summary>
    public required Guid From { get; set; }
    /// <summary>Where that card is, or null when it is not in the window: then the page fades.</summary>
    public MapBox? Card { get; set; }
    /// <summary>It is there, or on its way there, and not on its way back.</summary>
    public bool Opens { get; set; }
    public bool Landed { get; set; }
    /// <summary>Counts its ways: the end of one that was not gone to its end says nothing.</summary>
    public int Way { get; set; }
}

/// <summary>
/// Coming closer, as the other apps do it: the card that was pressed grows until it is the page, and going back it shrinks to its
/// place. It can be turned around at any moment, and another card can be pressed while one is still on its way back. From one
/// neighbour to the next only the page changes.
/// </summary>
public sealed class Crossings
{
    /// <summary>How long the second half of a double click may take: what just came under the pointer does not take it.</summary>
    public static readonly TimeSpan DoubleClick = TimeSpan.FromSeconds(0.5);
    private readonly List<Crossing> _all = [];

    /// <summary>The newest lies on top.</summary>
    public IReadOnlyList<Crossing> All => _all;

    public Crossing? Open => _all.LastOrDefault() is { Opens: true } last ? last : null;

    /// <summary>The page covers everything behind it, which rests then.</summary>
    public bool Covered => Open is { Landed: true };

    /// <summary>The cards that are out: until its page lands in it again, the page is the card.</summary>
    public IReadOnlyList<Guid> Away => _all.Where(one => one.Card != null).Select(one => one.From).ToArray();

    /// <summary>A window that opens on a page opens there, without the way to it.</summary>
    public Crossing Start(Guid id)
    {
        _all.Clear();
        _all.Add(new() { Shows = id, From = id, Opens = true, Landed = true });
        return _all[0];
    }

    /// <param name="card">Where a card is, or null when none of it is in the window.</param>
    /// <returns>What shows it. Its <see cref="Crossing.Way"/> is another one if it has to move for that.</returns>
    public Crossing Come(Guid id, Func<Guid, MapBox?> card)
    {
        if (_all.LastOrDefault() is { } last && (last.Opens || last.Shows == id))
        {
            // A neighbour, or the same one again: it was on its way back and turns around.
            last.Shows = id;
            if (!last.Opens) (last.Opens, last.Way) = (true, last.Way + 1);
            return last;
        }
        _all.Add(new() { Shows = id, From = id, Card = card(id), Opens = true, Way = 1 });
        return _all[^1];
    }

    /// <returns>What goes back, or null when nothing was open.</returns>
    public Crossing? Leave(Func<Guid, MapBox?> card)
    {
        if (Open is not { } last) return null;
        // Its card may have moved behind it, or a neighbour's is the one now.
        (last.Opens, last.Landed, last.From, last.Card) = (false, false, last.Shows, card(last.Shows));
        last.Way++;
        return last;
    }

    /// <summary>A way came to its end.</summary>
    /// <returns>Whether it still counts: it was not turned around since.</returns>
    public bool End(Crossing crossing, int way)
    {
        if (crossing.Way != way || _all.IndexOf(crossing) is not (var at and >= 0)) return false;
        if (!crossing.Opens) { _all.RemoveAt(at); return true; }
        crossing.Landed = true;
        // Whatever was still on its way back is behind it now.
        _all.RemoveRange(0, at);
        return true;
    }

    /// <summary>A card, when any of it is in the window.</summary>
    public static bool InSight(MapBox card, double width, double height) => card is { Width: > 0, Height: > 0 } && card.Meets(new(0, 0, width, height));
}

/// <summary>How much nearer everything around a card has come: about the card's middle, which stays where it is.</summary>
public readonly record struct Push(double Scale, double X, double Y)
{
    public static readonly Push None = new(1, 0, 0);

    public static Push About(MapBox card)
    {
        const double scale = 1.18;
        return new(scale, card.MidX * (1 - scale), card.MidY * (1 - scale));
    }
}
