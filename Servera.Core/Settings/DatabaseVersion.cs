using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Servera.Core.Settings;

/// <summary>How long the release a database runs is supported (ADR 0029).</summary>
/// <param name="State">"supported", "ending", "ended" or "unknown".</param>
public sealed record SupportWindow(string State, string? Eol = null)
{
    /// <summary>How long it gets security fixes, and whether that is a reason to act: from half a year before the end.</summary>
    [JsonIgnore]
    public (string Text, bool Ends)? Words => State == "unknown" || !DateOnly.TryParseExact(Eol, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? null
        : day.ToString("d MMM yyyy", CultureInfo.InvariantCulture) is var end && State == "supported" ? ($"Security fixes until {end}", false)
        : State == "ended" ? ($"No security fixes since {end}", true) : ($"Security fixes end on {end}", true);
}

/// <summary>What a running database says it is: <c>GET /services/{id}/database/version</c>. Each engine says something of its own.</summary>
/// <param name="Targets">Only PostgreSQL: where it can go.</param>
/// <param name="Flavor">Only MySQL: "mariadb" or "mysql".</param>
/// <param name="Modules">Only Redis, which says in <paramref name="Server"/> whether it is Valkey.</param>
/// <param name="Compatibility">Only MongoDB: the release whose format the data is in, older than the server's until its upgrade is finished.</param>
/// <param name="CodePoint">It sorts text by code point.</param>
public sealed partial record DatabaseVersion(
    string Version, string? Image = null, SupportWindow? Support = null, IReadOnlyList<string>? Targets = null, string? Flavor = null, IReadOnlyList<string>? Modules = null,
    string? Server = null, string? Compatibility = null, string? Collation = null, bool CodePoint = false, Rebuild? Rebuild = null)
{
    private static readonly (string Part, string Name)[] Products = [("valkey", "Valkey"), ("redis", "Redis"), ("mariadb", "MariaDB"), ("mysql", "MySQL"), ("mongo", "MongoDB"), ("postgres", "PostgreSQL")];

    /// <summary>"PostgreSQL 17.12", "Valkey 9.0.1".</summary>
    [JsonIgnore]
    public string Name => $"{(Targets != null ? "PostgreSQL" : Flavor != null ? Flavor == "mariadb" ? "MariaDB" : "MySQL" : Modules != null ? Server == "redis" ? "Redis" : "Valkey" : "MongoDB")} {Version}";

    /// <summary>"9.0" while the data of a MongoDB 9.0.9 is still in an older format: the upgrade to finish.</summary>
    [JsonIgnore]
    public string? Unfinished => Compatibility is { } format && string.Join('.', Version.Split('.').Take(2)) is var series && series != format ? series : null;

    /// <summary>"Valkey 9" from "valkey/valkey-bundle:9-alpine".</summary>
    public static string Named(string image)
    {
        var plain = image.Split('@')[0];
        var colon = plain.LastIndexOf(':') is var at && at > plain.LastIndexOf('/') ? at : plain.Length;
        var path = plain[..colon];
        if (Products.FirstOrDefault(one => path.Contains(one.Part, StringComparison.Ordinal)).Name is not { } name) return path;
        return Number().Match(plain[colon..]) is { Success: true } number ? $"{name} {number.Groups[1].Value}" : name;
    }

    /// <summary>"JSON", "Bloom filters": what it was given beside keys and values.</summary>
    public static string Module(string id) => id.ToLowerInvariant() switch
    {
        "json" or "rejson" => "JSON",
        "search" => "Search",
        "bf" => "Bloom filters",
        "ldap" => "LDAP",
        "timeseries" => "Time series",
        "vectorset" => "Vector sets",
        _ => id,
    };

    [GeneratedRegex(@"\A:([0-9]+(?:\.[0-9]+)*)")]
    private static partial Regex Number();
}

/// <summary>A PostgreSQL that is moved to another version, image or sorting (ADR 0027).</summary>
/// <param name="Status">"running", "switched", "failed" or what it came to long ago.</param>
/// <param name="Step">The one it is at.</param>
public sealed record Rebuild(string Status, string Step = "", string Detail = "", RebuildFacts? Doc = null, DateTimeOffset? SwitchedAt = null, DateTimeOffset? FinishedAt = null)
{
    private bool Upgrades => Doc != null && Doc.FromMajor != Doc.ToMajor;

    /// <summary>It copies, counts, switches or goes back: what that is called, and the step in words.</summary>
    [JsonIgnore]
    public (string Title, string Step)? Working => Status != "running" && (Status != "switched" || Step == "") ? null : (Step == "rolling-back" ? "Going back" : Upgrades ? $"Upgrading to {Doc!.ToMajor}" : "Rebuilding", Step switch
    {
        "checking" => "Checking the image",
        "read-only" => "Pausing writes",
        "copying" => "Copying every database. Reads work, writes wait.",
        "verifying" => "Counting the rows on both sides. Reads work, writes wait.",
        "switching" => "Restarting on the copy",
        "rolling-back" => "Restarting on the old data",
        _ => "Starting",
    });

    /// <summary>It runs on the new data, and the old is kept until someone says that all is well.</summary>
    public SettingLine? Switched(DateTimeOffset now) => Status != "switched" || Step != "" ? null
        : new(Upgrades ? $"Upgraded from {Doc!.FromVersion ?? Doc.FromMajor}" : SwitchedAt is { } at ? $"Rebuilt {Format.Ago(at, now)}" : "Rebuilt")
        {
            Note = Detail != "" ? Detail : $"{(Doc?.Rows > 0 ? $"All {Format.Plural(Doc.Rows, "row")} are there. " : "")}The old data stays until you finish.",
            Ink = Detail != "" ? "danger" : "fg-muted",
        };

    /// <summary>A failure is told for three days; then the database has long been running as before.</summary>
    public string? Failed(DateTimeOffset now)
    {
        if (Status != "failed" || FinishedAt is not { } at || now - at >= TimeSpan.FromDays(3)) return null;
        var why = Detail.EndsWith('.') ? Detail[..^1] : Detail;
        // Where it takes no writes yet, or going back failed too, it does not run as before, and the reason says so.
        var after = Doc?.ReadOnly is { Length: > 0 } || why.Contains("runs as before", StringComparison.Ordinal) || why.Contains("going back failed", StringComparison.Ordinal) ? "" : " The database runs as before.";
        return $"The {(Upgrades ? "upgrade" : "rebuild")} failed {Format.Ago(at, now)}: {why}.{after}";
    }
}

/// <param name="ReadOnly">Why it failed, while the old data takes no writes all the same.</param>
public sealed record RebuildFacts(string FromMajor, string ToMajor, string? FromVersion = null, long Rows = 0, string? ReadOnly = null);

/// <summary>The last reset of the password, remembered until Servera restarts: <c>GET /services/{id}/database/password-rotation</c>.</summary>
public sealed record PasswordReset(string Status, IReadOnlyList<string>? Steps = null, string? Error = null);

/// <summary>What PostgreSQL can be given (ADR 0027): <c>GET /services/{id}/database/extensions</c>.</summary>
/// <param name="Installed">Its version there; null where it is not.</param>
/// <param name="Preload">It is loaded when the server starts.</param>
/// <param name="Declared">It comes with the next deploy.</param>
public sealed record DatabaseExtension(string Name, string Version, string Category, string? Installed = null, string? Comment = null, bool Preload = false, bool Declared = false)
{
    /// <summary>What some are called by everyone but PostgreSQL.</summary>
    private static readonly Dictionary<string, string> Also = new() { ["vector"] = "pgvector", ["age"] = "cypher", ["pg_trgm"] = "trigram fuzzy", ["timescaledb"] = "timescale" };

    /// <summary>What most databases reach for first.</summary>
    private static readonly string[] Popular = ["vector", "postgis", "pg_cron", "timescaledb", "pg_trgm", "pgcrypto", "uuid-ossp", "pg_stat_statements"];

    /// <summary>The order categories are read in; what an image has beyond Servera's comes last.</summary>
    private static readonly string[] Categories =
        ["AI & search", "Geography", "Time series & analytics", "Graph", "Jobs & partitions", "Monitoring & tuning", "Security", "Foreign data", "Languages & development", "Data types", "Other"];

    /// <summary>Someone chose it, and it is there or comes with the next deploy. Every database has PL/pgSQL, and it cannot go.</summary>
    [JsonIgnore]
    public bool Chosen => (Installed != null || Declared) && !IsPart;

    [JsonIgnore]
    public bool Waits => Chosen && Installed == null;

    private bool IsPart => Name == "plpgsql";

    /// <summary>"1.3 · loads at start".</summary>
    [JsonIgnore]
    public string Facts => $"{Installed ?? Version}{(Preload ? " · loads at start" : "")}";

    /// <summary>What it is for, as a sentence without its full stop.</summary>
    [JsonIgnore]
    public string? About => Comment is { Length: > 0 } text ? char.ToUpperInvariant(text[0]) + (text.EndsWith('.') ? text[1..^1] : text[1..]) : null;

    /// <summary>"vector and 3 more": whose names are worth the room, the popular ones first.</summary>
    public static string InShort(IReadOnlyList<DatabaseExtension> mine, bool wide = true)
    {
        if (!wide && mine.Count > 1) return $"{mine.Count}";
        string[] names = [.. mine.OrderBy(one => Array.IndexOf(Popular, one.Name) is >= 0 and var rank ? rank : Popular.Length).ThenBy(one => one.Name, StringComparer.Ordinal).Select(one => one.Name)];
        return names.Length > 2 ? $"{names[0]} and {names.Length - 1} more" : names.Length == 0 ? "None" : string.Join(", ", names);
    }

    /// <summary>The list under its headings: the chosen ones, the popular ones, and the rest by category. A search leaves the popular ones where they belong.</summary>
    public static IReadOnlyList<(string Title, IReadOnlyList<DatabaseExtension> Items)> Shelves(IReadOnlyList<DatabaseExtension> all, string looked)
    {
        var wanted = looked.Trim();
        DatabaseExtension[] found = [.. all.Where(one => !one.IsPart && new[] { one.Name, one.Comment, one.Category, Also.GetValueOrDefault(one.Name) }.Any(text => text?.Contains(wanted, StringComparison.OrdinalIgnoreCase) == true))];
        DatabaseExtension[] rest = [.. found.Where(one => !one.Chosen)];
        DatabaseExtension[] best = wanted == "" ? [.. Popular.Select(name => rest.FirstOrDefault(one => one.Name == name)).OfType<DatabaseExtension>()] : [];
        (string Title, IReadOnlyList<DatabaseExtension> Items)[] shelves =
        [
            ("Installed", Ordered(found.Where(one => one.Chosen))),
            ("Popular", best),
            .. Categories.Select(title => (title, Ordered(rest.Except(best).Where(one => (Categories.Contains(one.Category) ? one.Category : "Other") == title)))),
        ];
        return [.. shelves.Where(one => one.Items.Count > 0)];

        // A name that starts with what is typed is most likely the one that is meant.
        IReadOnlyList<DatabaseExtension> Ordered(IEnumerable<DatabaseExtension> some) =>
            [.. some.OrderBy(one => wanted != "" && one.Name.StartsWith(wanted, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(one => one.Name, StringComparer.Ordinal)];
    }
}
