using System.Globalization;

namespace Servera.Core.Model;

/// <summary>When a job runs, as people say it.</summary>
public static class Schedule
{
    /// <summary>What one field of it allows.</summary>
    /// <param name="Any">It says nothing: * or ?.</param>
    private sealed record Allowed(SortedSet<int> At, bool Any)
    {
        public int? Only => At.Count == 1 ? At.Min : null;

        /// <summary>15 for every 15th, when that many go evenly into the whole and it begins at 0.</summary>
        public int? Every(int whole)
        {
            if (At.Count < 2 || whole % At.Count != 0) return null;
            var step = whole / At.Count;
            return At.All(one => one % step == 0) ? step : null;
        }
    }

    private static readonly (int From, int To, string[] Names)[] Fields =
    [
        (0, 59, []), (0, 23, []), (1, 31, []),
        (1, 12, ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"]),
        (0, 6, ["sun", "mon", "tue", "wed", "thu", "fri", "sat"]),
    ];

    /// <summary>The words the server takes for one.</summary>
    private static readonly Dictionary<string, string> Named = new()
    {
        ["@hourly"] = "0 * * * *",
        ["@daily"] = "0 0 * * *",
        ["@midnight"] = "0 0 * * *",
        ["@weekly"] = "0 0 * * 0",
        ["@monthly"] = "0 0 1 * *",
        ["@yearly"] = "0 0 1 1 *",
        ["@annually"] = "0 0 1 1 *",
    };

    /// <summary>The ones people choose most.</summary>
    private static readonly Dictionary<string, string> Chosen = new()
    {
        ["*/15 * * * *"] = "Every 15 minutes",
        ["0 * * * *"] = "Hourly",
        ["0 3 * * *"] = "Daily at 03:00 UTC",
        ["0 3 * * 1"] = "Weekly",
    };

    /// <summary>The name of a common one.</summary>
    public static string? Common(string schedule) => Chosen.GetValueOrDefault(schedule.Trim());

    /// <summary>That, or the words for one's own; null for one that has none and is told as it is written.</summary>
    public static string? Said(string schedule)
    {
        if (Common(schedule) is { } name) return name;
        var words = Words(schedule);
        return schedule.Trim() == "" || words.StartsWith(schedule.Trim(), StringComparison.Ordinal) ? null : char.ToUpperInvariant(words[0]) + words[1..];
    }

    /// <summary>"every 15 minutes", "Mondays at 03:00 UTC". One that has no short words is itself.</summary>
    public static string Words(string schedule)
    {
        var text = schedule.Trim();
        var itself = $"{text} UTC";
        if (Read(text) is not [var minutes, var hours, var days, var months, var weekdays]) return text;
        if (!months.Any) return itself;
        if (days.Any && weekdays.Any && hours.Only == null)
        {
            if (hours.Any && minutes.Every(60) is { } often) return often == 1 ? "every minute" : $"every {often} minutes";
            if (minutes.Only is not { } past || hours.Every(24) is not { } step) return itself;
            if (step == 1) return past == 0 ? "hourly" : $"hourly at :{past:00}";
            return past == 0 ? $"every {step} hours" : itself;
        }
        if (minutes.Only is not { } minute || hours.Only is not { } hour) return itself;
        var at = $"at {hour:00}:{minute:00} UTC";
        if (days.Any && weekdays.Any) return $"daily {at}";
        if (days.Any && weekdays.Only is { } weekday) return $"{CultureInfo.InvariantCulture.DateTimeFormat.DayNames[weekday]}s {at}";
        if (days.Any && weekdays.At.SetEquals([1, 2, 3, 4, 5])) return $"weekdays {at}";
        return weekdays.Any && days.Only is { } day ? $"on day {day} of the month {at}" : itself;
    }

    /// <summary>When it runs next, by UTC; null when that is never, or not known here ("@every 90m").</summary>
    public static DateTimeOffset? Next(string schedule, DateTimeOffset after)
    {
        if (Read(schedule.Trim()) is not [var minutes, var hours, var days, var months, var weekdays]) return null;
        var first = new DateTimeOffset(after.UtcDateTime.Date, TimeSpan.Zero);
        // The rarest day there is, a 29 February on a weekday, comes back within 28 years.
        for (var day = first; day < first.AddYears(29); day = day.AddDays(1))
        {
            bool date = days.At.Contains(day.Day), weekday = weekdays.At.Contains((int)day.DayOfWeek);
            // A day and a weekday both named: either will do.
            if (!months.At.Contains(day.Month) || !(days.Any || weekdays.Any ? date && weekday : date || weekday)) continue;
            foreach (var hour in hours.At)
            {
                foreach (var minute in minutes.At)
                {
                    if (day.AddMinutes(hour * 60 + minute) is var at && at > after) return at;
                }
            }
        }
        return null;
    }

    private static Allowed[]? Read(string text)
    {
        var parts = Named.GetValueOrDefault(text, text).ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != Fields.Length) return null;
        var read = parts.Zip(Fields, (part, field) => Read(part, field.From, field.To, field.Names)).OfType<Allowed>().ToArray();
        return read.Length == Fields.Length ? read : null;
    }

    private static Allowed? Read(string field, int from, int to, string[] names)
    {
        var (at, any) = (new SortedSet<int>(), false);
        foreach (var part in field.Split(','))
        {
            var step = part.Split('/');
            var star = step[0] is "*" or "?";
            var ends = step[0].Split('-');
            if (step.Length > 2 || ends.Length > 2) return null;
            var first = star ? from : Number(ends[0]);
            var last = star || (ends.Length == 1 && step.Length == 2) ? to : Number(ends[^1]);
            var every = step.Length == 2 ? Number(step[1]) : 1;
            if (first is not { } low || last is not { } high || every is not > 0 || low < from || high > to || low > high) return null;
            for (var one = low; one <= high; one += every.Value) at.Add(one);
            any |= star && every == 1;
        }
        return new(at, any);

        int? Number(string text) => Array.IndexOf(names, text) is var named and >= 0 ? named + from : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
    }
}
