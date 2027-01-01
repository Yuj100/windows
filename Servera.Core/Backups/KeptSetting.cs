using Servera.Core.Model;

namespace Servera.Core.Backups;

/// <summary>A line of how something is backed up: what it is, and what it is set to.</summary>
/// <param name="Note">What is different from that now, or that it could not be read.</param>
/// <param name="Waits">It comes with the next deploy.</param>
public sealed record KeptSetting(string Title, string? Value, string? Note = null, bool Bad = false, bool Waits = false)
{
    /// <summary>How a database is backed up, a line each.</summary>
    /// <param name="recovery">Null while it is not known.</param>
    /// <param name="failure">Why it could not be read.</param>
    /// <param name="wide">There is room for more words.</param>
    public static IReadOnlyList<KeptSetting> Of(CanvasService item, RecoveryState? recovery, string? failure, DateTimeOffset now, bool wide = true)
    {
        var rules = item.Config?.Backup ?? new();
        var all = new List<KeptSetting> { new("Back up", BackupWords.Schedule(rules.Schedule, now)), new("Keep for", Days(rules.RetentionDays ?? 14)) };
        if (item.Service.Database?.PointInTimeRecovery == true) all.Add(PointInTime(item, rules, recovery, failure, wide));
        // Only what is backed up by itself is tested by itself.
        if (rules.Scheduled)
        {
            var days = rules.DrillIntervalDays is { } set and not 0 ? set : 7;
            all.Add(new("Test a restore", days < 0 ? "Never" : days == 1 ? "Every day" : $"Every {Days(days)}"));
        }
        all.Add(new("Copies elsewhere", recovery == null ? null : recovery.Offsite ? "Every backup, encrypted" : "None"));
        return all;
    }

    private static string Days(int n) => Format.Plural(n, "day");

    /// <summary>How far back any second can be chosen. On or off waits for a deploy; how far does not.</summary>
    private static KeptSetting PointInTime(CanvasService item, BackupRules rules, RecoveryState? recovery, string? failure, bool wide)
    {
        const string title = "Point-in-time recovery";
        if (item.Service.Database?.Engine == "mysql")
        {
            // The binary log is always on in MySQL, and comes with a deploy in MariaDB. Its reach is what is kept.
            var on = recovery?.Pitr == true;
            var staged = !on && item.Config?.Deploy?.StartCommand?.Contains("--log-bin", StringComparison.Ordinal) == true;
            return new(title, failure != null || recovery == null ? null : !on && !staged ? "Off" : wide ? "As far as backups are kept" : "On", failure ?? (staged ? "Turns on with the next deploy" : null), Bad: failure != null, Waits: failure == null && staged);
        }
        // A start command of one's own is left as it is, and so is one from before Servera kept the log.
        if (recovery is { PitrSetting: true, Pitr: false }) return new(title, "Not available", "It does not archive its log. A new PostgreSQL does: import this data there.");
        var (meant, days) = (rules.Pitr != false, rules.PitrDays is > 0 and var set ? set : 7);
        var waits = recovery?.Archiving is { } keeps && keeps != meant;
        return new(title, !meant ? "Off" : !wide ? Days(days) : days == 1 ? "The last day" : $"The last {Days(days)}", failure ?? (waits ? $"Turns {(meant ? "on" : "off")} with the next deploy" : null), Bad: failure != null, Waits: failure == null && waits);
    }
}
