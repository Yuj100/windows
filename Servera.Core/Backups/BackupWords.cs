using Servera.Core.Model;

namespace Servera.Core.Backups;

/// <summary>Times and schedules, as a page of backups says them.</summary>
public static class BackupWords
{
    /// <summary>"Today, 03:17".</summary>
    public static string Moment(DateTimeOffset at, DateTimeOffset now) => $"{Format.Day(at, now)}, {Format.Clock(at)}";

    /// <summary>The same inside a sentence: "today, 03:17", "12 December, 03:17". A line never breaks within it.</summary>
    public static string InSentence(DateTimeOffset at, DateTimeOffset now, bool seconds = false) =>
        $"{Format.DayInWords(at, now)}, {(seconds ? Format.Time(at) : Format.Clock(at))}".Replace(' ', '\u00A0');

    /// <summary>When something began, after "since" or "from": today it is the time alone.</summary>
    public static string Since(DateTimeOffset at, DateTimeOffset now) => Format.DayInWords(at, now) == "today" ? Format.Clock(at) : InSentence(at, now);

    /// <summary>A start, to the minute, never earlier than it is: 14:02:11 is 14:03.</summary>
    public static DateTimeOffset Start(DateTimeOffset at) => at.AddTicks((TimeSpan.TicksPerMinute - at.Ticks % TimeSpan.TicksPerMinute) % TimeSpan.TicksPerMinute);

    /// <summary>"5 hr ago", "yesterday", "on 4 Mar 2026".</summary>
    public static string When(DateTimeOffset at, DateTimeOffset now) => Format.Ago(at, now) is var ago && ago == Format.Date(at) ? $"on {ago}" : ago;

    /// <summary>"at 06:17", "tomorrow at 06:17", "on 4 January at 06:17".</summary>
    public static string Ahead(DateTimeOffset at, DateTimeOffset now)
    {
        var clock = $"at {Format.Clock(at)}";
        return (at.LocalDateTime.Date - now.LocalDateTime.Date).Days switch { <= 0 => clock, 1 => $"tomorrow {clock}", _ => $"on {Format.DayInWords(at, now)} {clock}" };
    }

    /// <summary>"Every day at 06:17" in the time of whoever reads it, "Every 6 hours", "Mondays at 03:00 UTC".</summary>
    public static string Schedule(string? cron, DateTimeOffset now) => (cron ?? "").Trim() switch
    {
        "" => "Never",
        "17 3 * * *" => $"Every day at {Format.Clock(Model.Schedule.Next("17 3 * * *", now)!.Value)}",
        "17 */6 * * *" => "Every 6 hours",
        "17 * * * *" => "Every hour",
        var own => DeploymentWords.Upper(Model.Schedule.Words(own)),
    };
}
