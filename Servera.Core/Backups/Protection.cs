namespace Servera.Core.Backups;

/// <summary>What can be wrong, the worst first: what keeps the data from coming back at all, then what keeps it on one server.</summary>
public enum TroubleKind { Restore, Gap, Backup, Changes, Base, Test, Copy, Log }

/// <param name="Since">When it happened, or since when it has.</param>
/// <param name="Reason">Empty where the one before it gave the same.</param>
/// <param name="Still">What still holds, where that is known better than from the backups.</param>
public sealed record BackupTrouble(TroubleKind Kind, string Words, DateTimeOffset? Since, string Reason, string? Still = null)
{
    /// <summary>It goes on failing, rather than having failed once.</summary>
    public bool Lasts => Kind is TroubleKind.Changes or TroubleKind.Copy or TroubleKind.Log;

    /// <summary>"3 hr ago"; of what goes on failing, "since yesterday, 04:17": the last time it worked.</summary>
    public string? Time(DateTimeOffset now) => Since is not { } at ? null : Lasts ? $"since {BackupWords.Since(at, now)}" : BackupWords.When(at, now);
}

public enum FactKind { Why, Start, Gap, Next, Test, Where, Still }

public sealed record BackupFact(FactKind Kind, string Text);

/// <summary>The first thing a page of backups says.</summary>
/// <param name="Aside">When it happened, beside the title.</param>
/// <param name="Trouble">What is wrong, and leads.</param>
/// <param name="More">Everything else that is.</param>
public sealed record BackupHeadline(Tone Tone, string Title, IReadOnlyList<BackupFact> Facts, IReadOnlyList<BackupTrouble> More, string? Aside = null, BackupTrouble? Trouble = null, bool Busy = false)
{
    public bool Equals(BackupHeadline? other) => other != null && (Tone, Title, Aside, Trouble, Busy) == (other.Tone, other.Title, other.Aside, other.Trouble, other.Busy) && Facts.SequenceEqual(other.Facts) && More.SequenceEqual(other.More);
    public override int GetHashCode() => Title.GetHashCode(StringComparison.Ordinal);
}

/// <summary>A server that does not answer: whether what is on it runs, nobody can say.</summary>
/// <param name="Since">When it was last heard, for who may know.</param>
public sealed record ServerAway(string Server = "Its server", DateTimeOffset? Since = null);

/// <summary>From when the data can be brought back.</summary>
/// <param name="From">The first moment there is to choose, with point-in-time recovery.</param>
/// <param name="To">The last one, when it does not reach to now: the log is not copied, or the database is stopped.</param>
/// <param name="Good">The newest backup that can be put back.</param>
public sealed record BackupReach(DateTimeOffset? From = null, DateTimeOffset? To = null, KeptBackup? Good = null)
{
    /// <summary>"any second since 12 December, 14:03", "any second from … to today, 09:12", after "go back to".</summary>
    public string? AnySecond(DateTimeOffset now)
    {
        if (From is not { } from) return null;
        var start = BackupWords.Since(BackupWords.Start(from), now);
        return To is { } to ? $"any second from {start} to {BackupWords.InSentence(to, now)}" : $"any second since {start}";
    }
}

/// <summary>A backup as its row says it.</summary>
/// <param name="Value">How big it is, or how it is.</param>
/// <param name="Note">What is worth a second line.</param>
public sealed record BackupLine(KeptBackup Backup, string Value, Tone Tone, string? Note, Tone NoteTone);

/// <summary>
/// Everything known of how a database is backed up, and what that comes to. The same words as the dashboard's
/// (<c>web/src/features/backups/words.ts</c> in the main repository), with its tests: change both together.
/// </summary>
/// <param name="List">The newest first.</param>
/// <param name="Tests">The newest first; null where they are not known.</param>
/// <param name="Running">It runs: only then are backups made.</param>
public sealed record Protection(IReadOnlyList<KeptBackup> List, RecoveryState? Recovery, IReadOnlyList<RestoreTest>? Tests, BackupRules Rules, bool Running = true, ServerAway? Away = null)
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1), Day = TimeSpan.FromDays(1);

    private IEnumerable<KeptBackup> Own => List.Where(one => one.Own);

    /// <summary>What is wrong now.</summary>
    public IReadOnlyList<BackupTrouble> Troubles(DateTimeOffset now)
    {
        var all = new List<BackupTrouble>();
        // A restore somebody asked for: news for a day, not a state that lasts; for an hour where all is as it was.
        if (Recovery?.Restore is { FinishedAt: { } end } last && now - end < Day)
        {
            if (!string.IsNullOrEmpty(last.Error))
            {
                var (reason, unchanged) = BackupReason.Restore(last.Kind, last.Error);
                var still = last.Kind == "moment" ? "The database itself was not changed." : unchanged ? "Nothing was changed." : null;
                if (still == null || now - end < Hour) all.Add(new(TroubleKind.Restore, last.Kind == "import" ? "The last import failed" : "The last restore failed", end, reason, still));
            }
            else if (last.Short == true)
            {
                var goes = last.Reached is { } reached ? $"The new database goes only up to {BackupWords.InSentence(reached, now, seconds: true)}" : "The new database ends before the moment you chose";
                all.Add(new(TroubleKind.Gap, "The last restore ended early", end, $"{goes}: a part of the log is missing."));
            }
        }
        if (Own.FirstOrDefault(one => !one.Running) is { Failed: true } newest) all.Add(new(TroubleKind.Backup, "The last backup failed", newest.CreatedAt, BackupReason.Of(newest.StatusDetail)));
        if (Recovery?.Binlog is { Enabled: true, Error: { Length: > 0 } uncopied } log) all.Add(new(TroubleKind.Changes, "Changes are not being copied", log.ShippedAt, BackupReason.Of(uncopied)));
        if (Recovery?.Pitr == true && List.FirstOrDefault(one => !one.Own && !one.Running) is { Failed: true } full) all.Add(new(TroubleKind.Base, "The last full copy failed", full.CreatedAt, BackupReason.Of(full.StatusDetail)));
        if (Tests?.FirstOrDefault(one => !one.Running) is { Failed: true } test) all.Add(new(TroubleKind.Test, "The last test restore failed", test.FinishedAt ?? test.StartedAt, BackupReason.Of(test.Detail)));
        if (Recovery?.Offsite != true) return all;
        const string failing = "Copies elsewhere are failing";
        if (Own.FirstOrDefault(one => one.Good) is { OffsiteStatus: "failed" } good)
        {
            var copied = Own.FirstOrDefault(one => one.OffsiteStatus == "uploaded");
            all.Add(new(TroubleKind.Copy, failing, copied?.OffsiteAt ?? copied?.CreatedAt, BackupReason.Elsewhere(good.OffsiteDetail)));
        }
        else if (Recovery.WalShipping is { LastError: { Length: > 0 } error } copies) all.Add(new(TroubleKind.Log, failing, copies.LastShippedAt, BackupReason.Elsewhere(error)));
        return all;
    }

    public BackupReach Reach
    {
        get
        {
            var good = Own.FirstOrDefault(one => one.Good);
            if (Recovery is not { Pitr: true, Earliest: { } earliest }) return new(Good: good);
            var log = Recovery.Binlog;
            if (Away == null && Running && string.IsNullOrEmpty(log?.Error)) return new(earliest, Good: good);
            // A stopped database's log is only what was copied of it; without a copy it cannot be read at all. One on a server that
            // does not answer has its whole log there, up to when it was last heard.
            var to = Away != null ? Away.Since : Running ? log!.ShippedAt : log != null ? log.Latest : Recovery.Offsite ? Recovery.WalShipping?.LastShippedAt : null;
            return to > earliest ? new(earliest, to, good) : new(Good: good);
        }
    }

    /// <summary>Never better than it is: only what was made, tested or copied counts.</summary>
    public BackupHeadline Headline(DateTimeOffset now)
    {
        var (all, can) = (Troubles(now), Reach);
        if (Recovery?.Restore is { FinishedAt: null } doing)
        {
            var what = (doing.Kind, doing.To) switch
            {
                ("moment", { } to) => $"A new database, as it was {BackupWords.InSentence(to, now, seconds: true)}",
                ("backup", { } to) => $"The backup from {BackupWords.InSentence(to, now)}",
                _ => null,
            };
            var began = new BackupFact(FactKind.Next, $"Started {Format.Ago(doing.StartedAt, now)}");
            return new(Tone.Warning, doing.Kind == "import" ? "Importing…" : "Restoring…", what == null ? [began] : [new(FactKind.Why, what), began], all, Busy: true);
        }
        if (all is [var worst, ..])
        {
            // A reason that was just given is not given again, and what goes on failing says below since when.
            BackupTrouble[] more = [.. all.Skip(1).Zip(all, (one, before) => one.Reason == before.Reason ? one with { Reason = "" } : one)];
            return new(Tone.Danger, worst.Words, [Still(worst, can, now)], more, worst.Lasts ? null : worst.Time(now), worst);
        }
        BackupFact[] facts = [.. new[] { Unheard, Starting, Gap(can), Next(can, now), Tested(now), Copied }.OfType<BackupFact>()];
        if (can.AnySecond(now) is { } span) return new(can.To == null ? Tone.Success : Tone.Neutral, $"Can go back to {span}", facts, []);
        if (can.Good is { } good) return new(Of(good, now), $"Backed up {BackupWords.When(good.CreatedAt, now)}", facts, []);
        if (Own.Any(one => one.Running)) return new(Tone.Warning, "Making the first backup…", [.. facts.Where(one => one.Kind == FactKind.Where)], [], Busy: true);
        return new(Tone.Neutral, Rules.Scheduled || !Running ? "No backup yet" : "Not backed up", [.. facts.Where(one => one.Kind != FactKind.Test)], []);
    }

    /// <summary>Green while the schedule keeps up; a backup older than that waits for the next one.</summary>
    private Tone Of(KeptBackup good, DateTimeOffset now) => !Rules.Scheduled || !Running ? Tone.Neutral
        : Model.Schedule.Next(Rules.Schedule!, good.CreatedAt) is { } due && now >= due + 2 * Hour ? Tone.Warning : Tone.Success;

    // MARK: What else is known

    /// <summary>Why nothing can be done here now.</summary>
    private BackupFact? Unheard => Away == null ? null : new(FactKind.Why, $"{Away.Server} does not answer");

    /// <summary>Point-in-time recovery that is on but has nothing to start from yet: that is made at once.</summary>
    private BackupFact? Starting
    {
        get
        {
            if (!Running || Recovery is not { Pitr: true, Earliest: null, Archiving: not false }) return null;
            // MySQL starts from a backup, and none is made.
            if (Recovery.Binlog != null && !Rules.Scheduled) return null;
            return new(FactKind.Start, Recovery.WholeSince == null ? "Point-in-time recovery is starting" : "Point-in-time recovery is starting again");
        }
    }

    /// <summary>Why it reaches back less far than it is set to.</summary>
    private BackupFact? Gap(BackupReach can) => can.From != null && Recovery?.WholeSince != null ? new(FactKind.Gap, "Before that, a part of the log is missing") : null;

    /// <summary>When the next backup is made, where the last one does not say enough.</summary>
    private BackupFact? Next(BackupReach can, DateTimeOffset now)
    {
        if (can.From != null || (can.Good is { } good && Of(good, now) == Tone.Success)) return null;
        var has = can.Good != null;
        if (!Rules.Scheduled) return has ? new(FactKind.Next, "No backups are scheduled") : null;
        if (Away != null) return null;
        if (!Running) return new(FactKind.Next, has ? "The next one is made when it runs again" : "The first one is made when it runs");
        // A new database has its first within minutes, where point-in-time recovery needs one to start from. Whether MySQL keeps the
        // log for it is known once it was asked.
        if (!has && (Starting != null || Recovery?.Binlog is { ShippedAt: null, Error: null or "" })) return null;
        return Model.Schedule.Next(Rules.Schedule!, now) is { } at ? new(FactKind.Next, $"The {(has ? "next" : "first")} one is made {BackupWords.Ahead(at, now)}") : null;
    }

    /// <summary>What the last test restore showed; a failed one is a trouble.</summary>
    private BackupFact? Tested(DateTimeOffset now) => Tests switch
    {
        null or [{ Failed: true }, ..] => null,
        [{ Running: true }, ..] => new(FactKind.Test, "Testing a restore…"),
        [var last, ..] => new(FactKind.Test, $"Test restore passed {BackupWords.When(last.FinishedAt ?? last.StartedAt, now)}"),
        _ => !Rules.Scheduled ? null : new(FactKind.Test, Rules.DrillIntervalDays < 0 ? "Restores are not tested" : "No test restore yet"),
    };

    /// <summary>That nothing is copied elsewhere at all is said by the row that tells where the copies go.</summary>
    private BackupFact? Copied => Recovery?.Offsite == true && List.Any(one => one.Good) && !List.Any(one => one.OffsiteStatus == "uploaded") ? new(FactKind.Where, "Not copied elsewhere yet") : null;

    /// <summary>What still holds while something is wrong.</summary>
    private BackupFact Still(BackupTrouble trouble, BackupReach can, DateTimeOffset now)
    {
        return new(FactKind.Still, Says());

        string Says()
        {
            if (Away != null) return $"{Away.Server} does not answer: nothing can be restored until it does.";
            switch (trouble.Kind)
            {
                case TroubleKind.Test when Tests![0].Running: return "Testing again…";
                case TroubleKind.Test: return Tests!.FirstOrDefault(one => one.Status == "succeeded") is { } passed ? $"One passed {BackupWords.When(passed.FinishedAt ?? passed.StartedAt, now)}." : "None has passed yet.";
                case TroubleKind.Copy or TroubleKind.Log:
                    return $"No {(trouble.Kind == TroubleKind.Copy ? "backup has" : "changes have")} reached it {(trouble.Since is { } since ? $"since {BackupWords.Since(since, now)}" : "yet")}.";
                case TroubleKind.Gap:
                    // The restore had a new full copy made: nothing leads past the gap from an older one.
                    var again = List.FirstOrDefault(one => !one.Own && one is { Good: true, FinishedAt: not null } && one.CreatedAt >= Recovery!.Restore!.StartedAt)?.FinishedAt;
                    return again is { } whole ? $"Any second since {BackupWords.Since(BackupWords.Start(whole), now)} can be reached." : "From the next full copy on, any second can be reached again.";
            }
            if (trouble.Still is { } holds) return holds;
            if (can.AnySecond(now) is { } span) return $"You can still go back to {span}.";
            return can.Good is { } good ? $"The newest good backup is from {BackupWords.InSentence(good.CreatedAt, now)}." : "There is no good backup yet.";
        }
    }

    // MARK: The list

    /// <summary>The backups people restore. One that is not simply there says why, and each reason is given once.</summary>
    /// <param name="leads">The top of the page tells why the newest one failed.</param>
    public IReadOnlyList<BackupLine> Lines(bool leads)
    {
        KeptBackup[] own = [.. Own];
        var newest = own.FirstOrDefault(one => !one.Running);
        // Told apart only where some of them have a copy elsewhere.
        var copied = own.Any(one => one.OffsiteStatus is "uploaded" or "failed");
        var given = new HashSet<string>();
        return [.. own.Select(one =>
        {
            if (one.Running) return new BackupLine(one, "Backing up…", Tone.Warning, null, Tone.Neutral);
            if (one.Failed)
            {
                var reason = BackupReason.Of(one.StatusDetail);
                return new BackupLine(one, "Failed", Tone.Danger, given.Add(reason) && !(leads && one == newest) ? reason : null, Tone.Danger);
            }
            var size = one.SizeBytes is { } bytes ? Format.Bytes(bytes) : Format.Unknown;
            if (one is { Good: true, StatusDetail: { Length: > 0 } detail }) return new BackupLine(one, size, Tone.Neutral, detail, Tone.Warning);
            return new BackupLine(one, size, Tone.Neutral, one.Good && copied && one.OffsiteStatus is "none" or "failed" ? "On this server only" : null, Tone.Neutral);
        })];
    }
}
