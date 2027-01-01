using System.Text.RegularExpressions;

namespace Servera.Core.Backups;

/// <summary>
/// Why a backup, a restore or an import failed, in words a person can act on. The server passes on what the database's own tools
/// printed; what nobody has put into words yet stays as they wrote it. The same words as the dashboard's
/// (<c>web/src/features/backups/reasons.ts</c> in the main repository).
/// </summary>
public static partial class BackupReason
{
    /// <summary>The database itself, and the server it stands on.</summary>
    private static readonly IReadOnlyList<(Regex Pattern, Func<Match, string> Say)> Here =
    [
        Rule("no space left on device", "The server’s disk is full. Make room on it, then try again."),
        Rule(Refused, "The database refuses the password in its variables: it was changed in only one of the two places."),
        Rule("system is starting up", "The database was still starting."),
        Rule("system is shutting down", "The database was stopping."),
        Rule("system is in recovery mode", "The database had crashed and was recovering."),
        Rule(@"no such container|container \S+ is not running", "It was stopped or deployed again meanwhile."),
        Rule("connection refused|can't connect to|could not connect", "The database did not answer."),
        Rule("""extension "([^"]+)" is not available|could not access file "(?:\$libdir/)?([^"]+)""", said => $"The extension {First(said)} is missing in the database’s image."),
        Rule(@"exit(?:ed with code)? 137\b", "It was stopped from outside, most likely for lack of memory."),
        Rule("dump produced no data", "It came out empty."),
        Rule("deadline exceeded", "It took too long and was stopped."),
        Rule(@"^node is offline\z", "Its server is offline."),
    ];

    /// <summary>The database elsewhere that an import reads from. While it cannot be read, nothing here changes.</summary>
    private static readonly IReadOnlyList<(Regex Pattern, Func<Match, string> Say)> There =
    [
        Rule("""translate host name "([^"]+)"|server host '([^']+)'|lookup (\S+?)(?: on \S+)?: no such host| at (\S+):\d+: name (?:does not resolve|or service not known)""", said => $"There is no server named {First(said)}."),
        Rule(Refused, "The other database refuses this user or password."),
        Rule("""database "([^"]+)" does not exist""", said => $"There is no database named {said.Groups[1].Value} there."),
        Rule(@"server version: (\d+)[^;]*; pg_dump version: (\d+)", said => $"The other database is PostgreSQL {said.Groups[1].Value}, this one {said.Groups[2].Value}. It can only be copied into one that is as new."),
        Rule(@"connection refused|can't connect to .*\((?:61|111)\)", "The other database refuses the connection. Check its address and its port."),
        Rule("time(?:d )?out|deadline exceeded|no route to host|network is unreachable|can't connect to|could not connect", "The other database does not answer. Check its address, and that it lets this server in."),
    ];

    private const string Refused = "password authentication failed|access denied for user|authentication failed|WRONGPASS|NOAUTH";

    private static (Regex, Func<Match, string>) Rule(string pattern, Func<Match, string> say) => (new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), say);
    private static (Regex, Func<Match, string>) Rule(string pattern, string says) => Rule(pattern, _ => says);

    private static string First(Match said) => said.Groups.Values.Skip(1).FirstOrDefault(one => one.Success)?.Value ?? "";

    private static string? Find(IReadOnlyList<(Regex Pattern, Func<Match, string> Say)> known, string text)
    {
        foreach (var (pattern, say) in known)
        {
            if (pattern.Match(text) is { Success: true } said) return say(said);
        }
        return null;
    }

    /// <summary>Why something failed.</summary>
    public static string Of(string? text)
    {
        // MySQL's log is read like a backup, file by file.
        var error = LogFile().Replace((text ?? "").Trim(), said => said.Groups[1].Value == "file" ? "a file of the log" : "the log's copy");
        if (CopyUnread().Match(error) is { Success: true } copy)
        {
            var answer = StorageProblem.Reason(copy.Groups[2].Value);
            return Sentences.Of(copy.Groups[1].Value + (answer.StartsWith("The storage", StringComparison.Ordinal) ? $"t{answer[1..]}" : answer));
        }
        if (Find(Here, error) is { } known) return known;
        var own = Sentences.Of(StorageProblem.WithoutFiles(Wrapping().Replace(error, "")));
        return own == "" ? "The server gave no reason." : own;
    }

    /// <summary>Why data was not brought back, and whether what was there is certainly as it was.</summary>
    /// <param name="kind">"backup", "moment" or "import".</param>
    public static (string Reason, bool Unchanged) Restore(string kind, string error)
    {
        var begins = Untouched().Match(error);
        var text = error[begins.Length..];
        if (begins.Success && begins.Groups[1].Value != "nothing was changed") return ($"What it holds now could not be backed up first. {Of(text)}", true);
        // Its own address is this one's: what failed there is on the side that is written to.
        var other = kind == "import" && !text.Contains("\"127.0.0.1\"", StringComparison.Ordinal) ? Find(There, text) : null;
        return (other ?? Of(text), begins.Success || other != null);
    }

    /// <summary>What keeps a copy from the storage elsewhere: most often the storage, else what is read here to copy it.</summary>
    public static string Elsewhere(string? error) => StorageProblem.Of(error ?? "") == null ? Of(error) : StorageProblem.Reason(error!);

    [GeneratedRegex(@"^replay the binary log: \S+\.\d+: the backup's (file|copy)")]
    private static partial Regex LogFile();

    [GeneratedRegex(@"^(.*elsewhere (?:could not|cannot) be read: )([\s\S]+)\z")]
    private static partial Regex CopyUnread();

    /// <summary>What wraps a tool's own words: how it was called, and the number it ended with.</summary>
    [GeneratedRegex(@"^(?:(?:(?:dump|restore|the archiver) exited with code \d+|restore failed|exit \d+|pg_\w+: error): *)+", RegexOptions.IgnoreCase)]
    private static partial Regex Wrapping();

    /// <summary>The safety backup, or the first look at the other database, failed: nothing was touched.</summary>
    [GeneratedRegex("^(nothing was changed|safety backup failed, nothing was copied|safety backup before restore failed, restore aborted|the backup of the current contents failed, so nothing was restored): ")]
    private static partial Regex Untouched();
}
