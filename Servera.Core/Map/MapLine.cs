namespace Servera.Core.Map;

/// <summary>
/// The way of a line between two cards (<c>connectionPath.ts</c>): from the sides that face each other, the ends sliding
/// toward one another, straight where the cards share enough of a side.
/// </summary>
public readonly record struct MapLine
{
    public const double ArrowLength = 7;

    public MapPoint From { get; }
    public MapPoint To { get; }
    /// <summary>It leaves and enters at the sides, instead of above and below.</summary>
    public bool Across { get; }
    /// <summary>Where it bends: midway between the cards, so that lines from both sides run as one.</summary>
    public double Bend { get; }

    /// <param name="gap">Room between a card and the start of its line; the arrow touches the card it points at.</param>
    public MapLine(MapBox s, MapBox t, double gap)
    {
        var acrossGap = Math.Abs(t.MidX - s.MidX) - (s.Width + t.Width) / 2;
        var downGap = Math.Abs(t.MidY - s.MidY) - (s.Height + t.Height) / 2;
        Across = acrossGap >= downGap;
        if (Across)
        {
            var right = t.MidX >= s.MidX;
            var shared = Shared(s.Y, s.Bottom, t.Y, t.Bottom);
            From = new(right ? s.Right + gap : s.X - gap, shared ?? Slide(s.Y, s.Height, t.MidY));
            To = new(right ? t.X : t.Right, shared ?? Slide(t.Y, t.Height, s.MidY));
            Bend = ((right ? s.Right : s.X) + To.X) / 2;
        }
        else
        {
            var below = t.MidY >= s.MidY;
            var shared = Shared(s.X, s.Right, t.X, t.Right);
            From = new(shared ?? Slide(s.X, s.Width, t.MidX), below ? s.Bottom + gap : s.Y - gap);
            To = new(shared ?? Slide(t.X, t.Width, s.MidX), below ? t.Y : t.Bottom);
            Bend = ((below ? s.Bottom : s.Y) + To.Y) / 2;
        }
    }

    /// <summary>Which way it points where it ends.</summary>
    public MapPoint Direction => Across ? new(To.X >= From.X ? 1 : -1, 0) : new(0, To.Y >= From.Y ? 1 : -1);

    /// <summary>
    /// The corners of its way, from its end so that its dashes line up with those of others that end there, and short of
    /// that end by the arrow's length.
    /// </summary>
    public IReadOnlyList<MapPoint> Corners()
    {
        var end = new MapPoint(To.X - Direction.X * ArrowLength, To.Y - Direction.Y * ArrowLength);
        if (Across && Math.Abs(From.Y - end.Y) >= 0.5) return [end, new(Bend, end.Y), new(Bend, From.Y), From];
        if (!Across && Math.Abs(From.X - end.X) >= 0.5) return [end, new(end.X, Bend), new(From.X, Bend), From];
        return [end, From];
    }

    /// <summary>The arrow's point and the two ends of its foot.</summary>
    public (MapPoint Tip, MapPoint Left, MapPoint Right) Arrow(double size)
    {
        double half = 4.5 * size, length = ArrowLength * size;
        var d = Direction;
        var foot = new MapPoint(To.X - d.X * length, To.Y - d.Y * length);
        return (To, new(foot.X - d.Y * half, foot.Y + d.X * half), new(foot.X + d.Y * half, foot.Y - d.X * half));
    }

    private static double? Shared(double aFrom, double aTo, double bFrom, double bTo)
    {
        double from = Math.Max(aFrom, bFrom), to = Math.Min(aTo, bTo);
        return to - from >= 24 ? (from + to) / 2 : null;
    }

    /// <summary>As close to <paramref name="toward"/> as the side allows, a quarter of the side away from its corners.</summary>
    private static double Slide(double start, double length, double toward)
    {
        var margin = Math.Min(Math.Max(length * 0.25, 20), length / 2);
        return Math.Min(Math.Max(toward, start + margin), start + length - margin);
    }
}
