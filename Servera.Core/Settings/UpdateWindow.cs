using System.Globalization;

namespace Servera.Core.Settings;

/// <summary>
/// When a newer image is taken by itself (ADR 0053): hours in UTC, and the days, 0 for Sunday; none for every day
/// (<c>web/src/lib/updateWindow.ts</c>).
/// </summary>
public sealed record UpdateWindow(int Start, int End, IReadOnlyList<int> Days)
{
    /// <summary>A week from Monday on.</summary>
    private static readonly int[] Week = [1, 2, 3, 4, 5, 6, 0];

    public static UpdateWindow? Of(SavedSettings saved)
    {
        const string path = "source.autoUpdate";
        if (saved[path] == null) return null;
        return new(Number("startHour") ?? 2, Number("endHour") ?? 5, saved[$"{path}.days"] is { ValueKind: System.Text.Json.JsonValueKind.Array } days ? [.. days.EnumerateArray().Select(one => one.GetInt32())] : []);

        int? Number(string name) => saved[$"{path}.{name}"] is { ValueKind: System.Text.Json.JsonValueKind.Number } n ? n.GetInt32() : null;
    }

    /// <summary>"Every day, 02:00–05:00 UTC"; without the hours when it is open all day.</summary>
    public string Words => Start == End ? OnDays : $"{OnDays}, {Hour(Start)}–{Hour(End)} UTC";

    /// <summary>In as few words as they take: "Weekdays", "Mon–Sat", "Mon, Wed, Fri".</summary>
    private string OnDays
    {
        get
        {
            int[] at = [.. Enumerable.Range(0, 7).Where(i => Days.Contains(Week[i]))];
            if (at.Length is 0 or 7) return "Every day";
            if (at is [0, 1, 2, 3, 4]) return "Weekdays";
            if (at is [5, 6]) return "Weekends";
            return at.Length > 2 && at[^1] - at[0] == at.Length - 1 ? $"{Name(at[0])}–{Name(at[^1])}" : string.Join(", ", at.Select(Name));

            static string Name(int i) => CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedDayNames[Week[i]];
        }
    }

    /// <summary>When it is open next: "within minutes", or "on Wednesday 02:00 UTC".</summary>
    public string Next(DateTimeOffset now)
    {
        for (var hours = 0; hours < 8 * 24; hours++)
        {
            var (day, hour) = ((int)now.UtcDateTime.AddHours(hours).DayOfWeek, now.UtcDateTime.AddHours(hours).Hour);
            // One that ends where it starts is the whole day.
            var open = Start < End ? hour >= Start && hour < End : hour >= Start || hour < End;
            // Past midnight it is still the window of the day it began on.
            var began = Start > End && hour < End ? (day + 6) % 7 : day;
            if (!open || (Days.Count > 0 && !Days.Contains(began))) continue;
            return hours == 0 ? "within minutes" : $"on {CultureInfo.InvariantCulture.DateTimeFormat.DayNames[day]} {Hour(hour)} UTC";
        }
        return "never";
    }

    private static string Hour(int hour) => $"{hour:00}:00";
}
