namespace Servera.Core.Frame;

/// <summary>
/// How the bar shares its width: the places stand in the middle for as long as the path has room beside them, then the path
/// gives way.
/// </summary>
public static class BarRoom
{
    /// <summary>As the dashboard's.</summary>
    public const double Height = 56;
    /// <summary>What stands in it is on the line of the window's own buttons, which are lower than the bar.</summary>
    public const double Line = 48;
    /// <summary>
    /// In a window narrower than this the places have a line of their own, under that one: from here on the six words of a
    /// function fit beside its name. It is the same for every page, so the bar never changes its height between two of them.
    /// </summary>
    public const double Wide = 900;
    /// <summary>From here on the bar has room for every name of the path and the state's words.</summary>
    public const double Roomy = 1100;
    public const double Gap = 8;
    /// <summary>The least the path keeps.</summary>
    public const double LeastPath = 140;
    /// <summary>What stays free beside the path to take the window by, where there are no places after it.</summary>
    public const double Grip = 24;

    /// <summary>How much of the window the bar takes from the page, with both of its lines.</summary>
    public static double Depth(double width) => width < Wide ? Height + PlacesHeight : Height;
    public const double PlacesHeight = 36;

    /// <summary>The room around a word of the places. In a line of their own they have it to themselves.</summary>
    public static double Air(int words, double width) => width >= 1280 ? 12 : width < Wide ? 10 : (words > 5 && width < Roomy) || width < 950 ? 5 : 8;

    /// <summary>How wide the path is, and where the places start and how wide they are.</summary>
    /// <param name="actions">What stands at the end, the window's own buttons with it.</param>
    public static (double Path, double Start, double Places) Fit(double width, double path, double places, double actions)
    {
        var end = Math.Max(0, width - actions - Gap);
        if (places <= 0) return (Math.Min(path, Math.Max(0, width - actions - Grip)), end, 0);
        places = Math.Min(places, Math.Max(0, end - Gap - Math.Min(path, LeastPath)));
        path = Math.Min(path, Math.Max(0, end - Gap - places));
        return (path, Math.Max(path + Gap, Math.Min((width - places) / 2, end - places)), places);
    }
}

/// <summary>When a name of the path gives way. What is no name never does.</summary>
public enum Turn { First, Next, Last, Never }

/// <summary>A part of the path.</summary>
/// <param name="Keeps">The least it keeps when it gives way.</param>
public readonly record struct PathPart(double Wants, Turn Turn = Turn.Never, double Keeps = 0)
{
    /// <summary>
    /// What a name keeps to be known by: never more than it fills, which would leave a gap after a short one.
    /// </summary>
    public static double Known(string name, double most) => Math.Min(most, name.Length * 0.4 * DesignTokens.Type("lead"));

    /// <summary>
    /// The names beside each other. Where they have less room than they want, one after the other gives way, each as far as
    /// it may.
    /// </summary>
    public static double[] Share(double room, IReadOnlyList<PathPart> parts)
    {
        double[] widths = [.. parts.Select(part => part.Wants)];
        var over = widths.Sum() - room;
        foreach (var turn in new[] { Turn.First, Turn.Next, Turn.Last })
        {
            for (var i = 0; i < widths.Length && over > 0; i++)
            {
                if (parts[i].Turn != turn) continue;
                var given = Math.Min(over, Math.Max(0, widths[i] - parts[i].Keeps));
                widths[i] -= given;
                over -= given;
            }
        }
        return widths;
    }
}
