namespace Servera.Core.Map;

/// <summary>A place on the map, or on the screen.</summary>
public readonly record struct MapPoint(double X, double Y);

/// <summary>A card's place, or all there is to see.</summary>
public readonly record struct MapBox(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double MidX => X + Width / 2;
    public double MidY => Y + Height / 2;

    public bool Contains(MapPoint p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;
    public bool Meets(MapBox other) => X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;

    public MapBox Union(MapBox other)
    {
        double x = Math.Min(X, other.X), y = Math.Min(Y, other.Y);
        return new(x, y, Math.Max(Right, other.Right) - x, Math.Max(Bottom, other.Bottom) - y);
    }
}

/// <summary>What the bar and the pills cover of the window.</summary>
public readonly record struct MapRoom(double Left, double Top, double Right, double Bottom);
