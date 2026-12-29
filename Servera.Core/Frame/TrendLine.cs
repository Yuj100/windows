namespace Servera.Core.Frame;

/// <summary>A value at a time.</summary>
public readonly record struct Reading(DateTimeOffset At, double Value);

/// <summary>The line of a small chart: its readings stand at their time, and a span nobody measured stays empty.</summary>
/// <param name="From">Where its span begins. Charts beside each other have the same one.</param>
/// <param name="limit">The most there can be: the scale reaches it.</param>
public sealed class TrendLine(IReadOnlyList<Reading> readings, DateTimeOffset from, DateTimeOffset until, double? limit = null)
{
    /// <summary>What was measured in its span, in order, cut where nothing was measured for longer than usual.</summary>
    public IReadOnlyList<IReadOnlyList<Reading>> Stretches { get; } = Cut([.. readings.Where(one => one.At >= from && one.At <= until && double.IsFinite(one.Value))]);

    public double Peak => Math.Max(0, Stretches.SelectMany(one => one).Select(one => one.Value).DefaultIfEmpty().Max());

    public double X(DateTimeOffset at, double width) => (at - from) / Span * width;

    /// <summary>A little air under the line and above its highest point.</summary>
    public double Y(double value, double height)
    {
        var top = Math.Max(limit ?? 0, Peak);
        return height - 10 - value / (top == 0 ? 1 : top) * (height - 13);
    }

    /// <summary>The reading that is closest to a point.</summary>
    public Reading? Near(double x, double width)
    {
        var at = from + Span * (x / Math.Max(width, 1));
        var all = Stretches.SelectMany(one => one).ToList();
        return all.Count == 0 ? null : all.MinBy(one => (one.At - at).Duration());
    }

    private TimeSpan Span => until - from is var span && span > TimeSpan.Zero ? span : TimeSpan.FromSeconds(1);

    private static List<IReadOnlyList<Reading>> Cut(Reading[] all)
    {
        TimeSpan[] steps = [.. all.Zip(all.Skip(1), (a, b) => b.At - a.At)];
        var usual = steps.Length > 1 ? steps.Order().ElementAt((steps.Length - 1) / 2) : TimeSpan.MaxValue / 3;
        var stretches = new List<List<Reading>>();
        for (var i = 0; i < all.Length; i++)
        {
            if (i == 0 || steps[i - 1] > 2.5 * usual) stretches.Add([all[i]]); else stretches[^1].Add(all[i]);
        }
        return [.. stretches];
    }
}
