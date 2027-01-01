namespace Servera.Core.Settings;

/// <summary>A copy of a PostgreSQL on another server that follows it (ADR 0032): <c>GET /services/{id}/standby</c>.</summary>
/// <param name="State">"none", "copying", "streaming", "disconnected" or "needs-copy".</param>
/// <param name="Sync">"sync" where each write waits until both have it.</param>
/// <param name="Node">The server it is on.</param>
/// <param name="PrimaryLost">The database's server is lost, and this one can become the database.</param>
/// <param name="CanAdd">One can be added, or else the reason why not.</param>
/// <param name="Previous">What a takeover left on the server before.</param>
public sealed record Standby(
    string State, long LagBytes = 0, string? Node = null, string? PrimaryNode = null, string? Reason = null, bool PrimaryLost = false, IReadOnlyList<LeftData>? Previous = null,
    string? Sync = null, Takeover? Takeover = null, bool CanAdd = false)
{
    /// <summary>The database's server is lost: said first, and alone.</summary>
    public SettingLine? Lost
    {
        get
        {
            if (!PrimaryLost) return null;
            var alone = Takeover is { Automatic: true, Fresh: true, Mode: "sync" };
            var standby = Node ?? "another server";
            return new($"{PrimaryNode ?? "Its server"} is lost") { Note = alone ? $"The standby on {standby} takes over by itself once most servers agree." : $"The standby on {standby} can take over.", Ink = "danger" };
        }
    }

    /// <summary>How the standby is, whether it takes over by itself, and what was left behind.</summary>
    public IReadOnlyList<SettingLine> Lines(DateTimeOffset now, bool wide = true)
    {
        List<SettingLine> all = [Follows(wide) with { Id = "standby" }];
        if (Takeover is { } takeover && (State != "none" || takeover.Automatic))
        {
            var says = takeover.Says(now);
            all.Add(SettingLines.Switched("Take over automatically", takeover.Automatic, takeover.Decides) with { Note = says?.Text, Ink = says?.Warning == true ? "warning" : "fg-muted" });
        }
        all.AddRange((Previous ?? []).Select((one, i) => new SettingLine($"Old data on {one.On}", one.Name) { Way = SettingWay.OldData, Which = i }));
        return all;
    }

    internal static string Sentence(string reason) => $"{char.ToUpperInvariant(reason[0])}{reason[1..]}.";

    private SettingLine Follows(bool wide)
    {
        const string title = "Standby";
        if (State == "none")
        {
            return (CanAdd ? "" : Reason ?? "") switch
            {
                "" => new(title, "None"),
                var why when why.Contains("second server", StringComparison.Ordinal) => new(title, "Needs a second server"),
                var why when why.Contains("must be running", StringComparison.Ordinal) => new(title, "Needs a running database"),
                var why => new(title, "None") { Note = Sentence(why) },
            };
        }
        var on = Node ?? "another server";
        var (value, busy, problem) = (State, Sync) switch
        {
            // Nothing is left to follow; what to do about that is said first on the page.
            _ when PrimaryLost => ($"On {on}", false, (string?)null),
            ("copying", _) => ($"Copying to {on}", true, null),
            ("disconnected", _) => ($"On {on}", false, "It is not connected, so it no longer follows the database."),
            ("needs-copy", _) => ($"On {on}", false, "It fell too far behind. Remove it and add it again: it is copied anew."),
            ("streaming", "sync") => ($"In sync on {on}", false, null),
            _ => ($"Catching up on {on}{(LagBytes > 0 ? $" · {Format.Bytes(LagBytes)} behind" : "")}", true, null),
        };
        // Where there is no room for a server's name beside another, it stands under the title.
        var under = !wide && problem == null;
        return new(title, under ? null : value) { Note = under ? value : problem, Ink = problem == null ? "fg-muted" : "danger", Busy = busy };
    }
}

/// <summary>The data on a server the database left. Only a hand on that server can delete it.</summary>
public sealed record LeftData(string Name, string Node, string Docker)
{
    public string On => Node == "" ? "a lost server" : Node;
}

public sealed record TakeoverVoter(string Name, bool Voting);

/// <summary>Automatic takeover: a majority of the servers decides, and nothing acknowledged is lost.</summary>
/// <param name="Available">It can be turned on, or else the reason why not.</param>
/// <param name="Fresh">Most of those that decide can be reached now.</param>
/// <param name="ReadAt">When they were last.</param>
/// <param name="Fenced">Those that stopped their copy after they were cut off.</param>
public sealed record Takeover(
    bool Automatic, bool Available = false, bool Fresh = false, string? Mode = null, string? Reason = null, DateTimeOffset? ReadAt = null, IReadOnlyList<string>? Fenced = null, IReadOnlyList<TakeoverVoter>? Voters = null)
{
    /// <summary>Who decides together that the database's server is lost.</summary>
    public string? Decides => Automatic && Voters is { Count: > 0 } ? $"{And([.. Voters.Select(one => one.Name)])} decide together that the server is lost." : null;

    /// <summary>What keeps it from taking over by itself, or from being turned on. Nothing when it is ready.</summary>
    public (string Text, bool Warning)? Says(DateTimeOffset now)
    {
        if (!Automatic) return !Available && Reason is { Length: > 0 } why ? (Standby.Sentence(why), false) : null;
        if (!Fresh)
        {
            var last = ReadAt is { } at ? $" for {Format.Ago(at, now).Replace(" ago", "", StringComparison.Ordinal)}" : "";
            return ($"Most of the servers that decide cannot be reached from here{last}. They still decide among themselves.", true);
        }
        if (Mode != "sync") return ("Not ready: the standby has to catch up first.", true);
        string[] away = [.. (Voters ?? []).Where(one => !one.Voting).Select(one => one.Name)];
        if (away.Length > 0) return ($"{And(away)} cannot vote.", true);
        return Fenced is { Count: > 0 } ? ($"{And(Fenced)} stopped its copy after it was cut off or replaced.", false) : null;
    }

    private static string And(IReadOnlyList<string> names) => names.Count < 2 ? string.Concat(names) : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";
}
