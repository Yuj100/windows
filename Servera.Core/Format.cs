using System.Globalization;

namespace Servera.Core;

/// <summary>Numbers as every Servera app writes them; <c>shared/words.json</c> has the cases.</summary>
public static class Format
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    /// <summary>A size, in steps of 1024: "512 B", "3.5 MB", "65 MB".</summary>
    public static string Bytes(long n)
    {
        double value = n;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1) { value /= 1024; unit++; }
        // 1023.99 MB is a GB when it is written.
        if (Trim(value) == "1024" && unit < Units.Length - 1) { value = 1; unit++; }
        return $"{Trim(value)} {Units[unit]}";
    }

    /// <summary>"1,234".</summary>
    public static string Count(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>How long ago, rounded down: "48 min ago", "yesterday"; after a month the date.</summary>
    public static string Ago(DateTimeOffset at, DateTimeOffset now)
    {
        var past = now - at;
        if (past < TimeSpan.FromMinutes(1)) return "just now";
        if (past < TimeSpan.FromHours(1)) return $"{(int)past.TotalMinutes} min ago";
        if (past < TimeSpan.FromDays(1)) return $"{(int)past.TotalHours} hr ago";
        if (past < TimeSpan.FromDays(2)) return "yesterday";
        return past < TimeSpan.FromDays(30) ? $"{(int)past.TotalDays} days ago" : at.LocalDateTime.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// When something happened, after what happened: "at 14:02", "yesterday around 14:02", "on 12 December at 14:02". A line
    /// never breaks before the time.
    /// </summary>
    public static string At(DateTimeOffset at, DateTimeOffset now, bool about = false)
    {
        DateTime then = at.LocalDateTime, today = now.LocalDateTime.Date;
        var clock = $"{(about ? "around" : "at")}\u00A0{then.ToString("HH:mm", CultureInfo.InvariantCulture)}";
        if (then.Date == today) return clock;
        if (then.Date == today.AddDays(-1)) return $"yesterday {clock}";
        return $"on {then.ToString(then.Year == today.Year ? "d MMMM" : "d MMMM yyyy", CultureInfo.InvariantCulture)} {clock}";
    }

    /// <summary>One decimal below ten, and none that is a zero.</summary>
    private static string Trim(double value)
    {
        var tenths = Math.Round(value * 10, MidpointRounding.AwayFromZero) / 10;
        return tenths >= 10
            ? Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture)
            : tenths.ToString("0.#", CultureInfo.InvariantCulture);
    }
}
