namespace Servera.Core.Frame;

/// <summary>How the projects stand on their page: one or two in the middle, many closer, so that they are still seen at once.</summary>
/// <param name="Left">Where the first of them starts.</param>
public readonly record struct Tiles(int Columns, double Width, double Left)
{
    public const double Gap = 20;
    public const double Down = 32;
    /// <summary>A card is so much wider than it is high.</summary>
    public const double Shape = 1.7;

    public static Tiles Of(int count, double room)
    {
        if (count < 3)
        {
            var columns = Math.Max(1, count);
            var width = Math.Min(360, (room - (columns - 1) * Gap) / columns);
            return new(columns, width, (room - columns * width - (columns - 1) * Gap) / 2);
        }
        var fits = Math.Max(1, (int)Math.Floor((room + Gap) / ((count > 12 ? 200 : 300) + Gap)));
        return new(fits, (room - (fits - 1) * Gap) / fits, 0);
    }
}
