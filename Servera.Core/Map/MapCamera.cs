namespace Servera.Core.Map;

/// <summary>Where the map looks: the point on the screen where its world begins, and how large it is drawn.</summary>
public readonly record struct MapCamera(double X, double Y, double Scale)
{
    public const double Smallest = 0.1;
    public const double Largest = 1.75;

    public MapPoint World(MapPoint p) => new((p.X - X) / Scale, (p.Y - Y) / Scale);
    public MapBox Screen(MapBox r) => new(X + r.X * Scale, Y + r.Y * Scale, r.Width * Scale, r.Height * Scale);

    /// <summary>The same view at another scale, about a point of the screen that stays where it is.</summary>
    public MapCamera Zoomed(double scale, MapPoint about)
    {
        scale = Math.Clamp(scale, Smallest, Largest);
        var w = World(about);
        return new(about.X - w.X * scale, about.Y - w.Y * scale, scale);
    }

    /// <summary>All of <paramref name="bounds"/> in the middle of what the bars leave free, never larger than it is.</summary>
    public static MapCamera Fitting(MapBox bounds, double width, double height, MapRoom room)
    {
        double freeWidth = Math.Max(width - room.Left - room.Right, 1), freeHeight = Math.Max(height - room.Top - room.Bottom, 1);
        double midX = room.Left + freeWidth / 2, midY = room.Top + freeHeight / 2;
        if (bounds.Width <= 0 || bounds.Height <= 0) return new(midX, midY, 1);
        var scale = Math.Clamp(Math.Min(freeWidth / bounds.Width, freeHeight / bounds.Height), Smallest, 1);
        return new(midX - bounds.MidX * scale, midY - bounds.MidY * scale, scale);
    }

    /// <summary>
    /// On the way to another view. What stays in place while the scale changes stays in place all the way, so coming closer
    /// goes straight at what is looked at.
    /// </summary>
    public MapCamera Towards(MapCamera to, double t)
    {
        double now, share;
        if (Math.Abs(to.Scale / Scale - 1) > 0.02)
        {
            now = Scale * Math.Pow(to.Scale / Scale, t);
            share = (now - Scale) / (to.Scale - Scale);
        }
        else
        {
            now = Scale + (to.Scale - Scale) * t;
            share = t;
        }
        return new(X + (to.X - X) * share, Y + (to.Y - Y) * share, now);
    }
}

/// <summary>How near the map is, and with it how much a card says.</summary>
public enum MapDistance { Away, Names, Far, Middle, Near }

/// <summary>
/// The sizes of a card at a scale, in the world's units. Its text never gets smaller than can be read: from afar it grows
/// on the card instead, and in the end it is all there is.
/// </summary>
public readonly record struct CardSizes(double Scale)
{
    private double Z => Math.Min(1, Scale);

    public MapDistance Distance => DistanceAt(Scale);
    public double Name => Distance <= MapDistance.Names ? 11 / Scale : 16 * Math.Max(1, 0.8125 / Z);
    public double Line => 13 * Math.Max(1, 0.923 / Z);
    public double Logo => Math.Min(2.1, Math.Max(1, 0.6 / Z));
    public double State => Math.Min(2.4, Math.Max(1, 0.8 / Z));
    /// <summary>Rims and lines, which would vanish if they shrank with the rest.</summary>
    public double Rim => Math.Max(1, 0.8 / Z);

    public static MapDistance DistanceAt(double scale) => scale switch
    {
        >= 0.8 => MapDistance.Near,
        >= 0.55 => MapDistance.Middle,
        >= 0.3 => MapDistance.Far,
        >= 0.22 => MapDistance.Names,
        _ => MapDistance.Away,
    };
}
