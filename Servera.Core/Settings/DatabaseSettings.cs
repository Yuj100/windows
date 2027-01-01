using Servera.Core.Data;

namespace Servera.Core.Settings;

/// <summary>A database's settings, on one page: how it is reached, what it runs, what stands in for it, and where.</summary>
public static class DatabaseSettings
{
    /// <summary>A standby is a copy (ADR 0032): its version, its password and the rest are its database's.</summary>
    public static IReadOnlyList<SettingGroup> Of(KnownSettings known)
    {
        var (own, postgres) = (known.Item.Service.StandbyOf == null, IsPostgres(known));
        List<SettingGroup> all = [];
        if (own && known.Standby?.Lost is { } lost) all.Add(new(lost));
        all.Add(new([AppSettings.Name(known), .. Public(known), .. own ? Password(known) : [], .. own && postgres ? Pooling(known) : []]));
        if (own) all.Add(new([.. Version(known), .. postgres ? Extensions(known) : [], .. AppSettings.Updates(known)]));
        if (postgres) all.Add(new([.. Standby(known)]));
        all.Add(AppSettings.Scale(known));
        all.Add(AlertList.Of(known));
        all.Add(own ? Advanced(known) : new(AppSettings.Private(known)));
        return all;
    }

    /// <summary>What may be asked of it: a standby is not asked what is its database's.</summary>
    public static bool IsPostgres(KnownSettings known) => (known.Item.Service.Database?.Engine ?? DataEngine.Of(known.Item.Service.Template)) == "postgres";

    /// <summary>A port of its own on the internet, and what it asks of clients.</summary>
    private static IEnumerable<SettingLine> Public(KnownSettings known)
    {
        const string title = "Public access";
        if (known.Ports == null) return [known.PortsUnread is { } why ? SettingLine.Failed(title, why) : SettingLine.Later(title)];
        var port = known.Ports.FirstOrDefault();
        List<SettingLine> all = [SettingLines.Switched(title, port != null, "A port of its own on the internet, for clients outside Servera. The variables get its address too.") with { Id = "public" }];
        if (port == null) return all;
        all.Add(new("Public address", port.Address) { IsCode = true, Copies = (port.Address, $"Copy {port.Address}") });
        if (port.Protocol is { Length: > 0 })
        {
            all.Add(SettingLines.Switched("Require TLS", port.RequireTls == true, $"Clients have to encrypt their connection, with a certificate for {port.Domain} that they can verify.") with
            {
                Note = port.RequireTls == true ? null : "Without it, a client can send its password and data in plain text.",
                Ink = "warning",
            });
        }
        return all;
    }

    /// <summary>Only while a new one is made, or that went wrong.</summary>
    private static IEnumerable<SettingLine> Password(KnownSettings known) => known.Reset switch
    {
        { Status: "running" } reset => [new("Password", "Resetting…") { Note = reset.Steps is { Count: > 0 } steps ? steps[^1] : null, Busy = true }],
        { Status: "failed" } reset => [new("Password") { Note = $"The last reset failed: {reset.Error ?? "no reason was given"}", Ink = "danger" }],
        _ => [],
    };

    /// <summary>A PgBouncer beside it (ADR 0062). Apps go through it once they use its reference.</summary>
    private static IEnumerable<SettingLine> Pooling(KnownSettings known)
    {
        var (on, reference) = (known.Saved.On("database.pooling.enabled"), $"${{{{{known.Item.Service.Name}.DATABASE_POOL_URL}}}}");
        yield return SettingLines.Switched("Connection pooling", on) with { Id = "pooling" };
        if (!on) yield break;
        yield return new("Pooled connection", known.Wide ? reference : null) { IsCode = true, Copies = (reference, "Copy Reference") };
        yield return new("Pool size", Format.Count((long)(known.Saved.Number("database.pooling.poolSize") ?? 20)));
    }

    /// <summary>The version, how long it gets security fixes, and under it whatever is not as it should be.</summary>
    private static IEnumerable<SettingLine> Version(KnownSettings known)
    {
        const string title = "Version";
        if (known.Running && known.Version == null)
        {
            yield return known.VersionUnread is { } why ? SettingLine.Failed(title, why) : SettingLine.Later(title);
            yield break;
        }
        var version = known.Running ? known.Version : null;
        var (rebuild, support) = (version?.Rebuild, version?.Support?.Words);
        var image = known.Item.Deployment?.Config?.Source?.Image ?? known.Saved.Text("source.image");
        var name = version?.Name ?? DatabaseVersion.Named(image);
        // Another image is chosen, and the database runs the old one until it is deployed.
        var chosen = known.Latest?.Config?.Source?.Image is { Length: > 0 } runs && known.Saved.Text("source.image") is { Length: > 0 } saved && saved != runs ? DatabaseVersion.Named(saved) : null;
        var waits = chosen == null ? null : chosen == (version?.Image is { } now ? DatabaseVersion.Named(now) : null) ? "A newer image waits for a deploy" : $"{chosen} waits for a deploy";
        var (working, failed) = (rebuild?.Working, rebuild?.Failed(known.Now));
        var (note, ink) = working is { } at ? (at.Step, "fg-muted") : failed != null ? (failed, "danger") : waits != null ? (waits, "change")
            // Without a pointer's tip it stands under the name.
            : support is { } words && (words.Ends || !known.Wide) ? (words.Text, words.Ends ? "warning" : "fg-muted") : (null, "fg-muted");
        string?[] facts = [support is { Ends: false } quiet ? quiet.Text : null, version?.Targets == null ? null : $"Sorted {(version.CodePoint ? "by code point" : $"as {version.Collation}")}"];
        var hint = string.Join(" · ", facts.OfType<string>());
        // A narrow row has no room for a name and a version: there the version is the name.
        yield return new(known.Wide || (working == null && name == "") ? title : working?.Title ?? name, known.Wide ? working?.Title ?? name : null) { Id = "version", Note = note, Ink = ink, Busy = working != null, Hint = hint == "" ? null : hint };
        if (rebuild?.Switched(known.Now) is { } switched) yield return switched;
        if (version?.Unfinished is { } to && waits == null) yield return new($"Upgrade to {to}") { Note = $"You can go back to {version.Compatibility} until you finish it. Do that once your apps work." };
        if (version?.Modules is { Count: > 0 } modules) yield return new("Modules", string.Join(", ", modules.Select(DatabaseVersion.Module)));
    }

    /// <summary>What was added to PostgreSQL; behind it everything its image has.</summary>
    private static IEnumerable<SettingLine> Extensions(KnownSettings known)
    {
        const string title = "Extensions";
        if (!known.Running) return [new(title, "Shown while it runs")];
        // What the database cannot be asked now, its version has said already.
        if (known.Extensions == null) return known.ExtensionsUnread is not { } why ? [SettingLine.Later(title)] : known.VersionUnread == null ? [SettingLine.Failed(title, why)] : [];
        DatabaseExtension[] mine = [.. known.Extensions.Where(one => one.Chosen)], waiting = [.. mine.Where(one => one.Waits)];
        return
        [
            new(title, DatabaseExtension.InShort(mine, known.Wide))
            {
                Note = waiting.Length == 0 ? null : $"{DatabaseExtension.InShort(waiting)} {(waiting.Length == 1 ? "waits" : "wait")} for a deploy",
                Id = "extensions",
                Ink = "change",
                Way = SettingWay.Extensions,
            },
        ];
    }

    private static IEnumerable<SettingLine> Standby(KnownSettings known)
    {
        const string title = "Standby";
        if (known.Item.Service.StandbyOf != null) return [new("Standby of", known.Original ?? "another database") { Way = known.Original == null ? SettingWay.None : SettingWay.Original }];
        return known.Standby?.Lines(known.Now, known.Wide) ?? [known.StandbyUnread is { } why ? SettingLine.Failed(title, why) : SettingLine.Later(title)];
    }

    /// <summary>What hardly anyone touches.</summary>
    private static SettingGroup Advanced(KnownSettings known)
    {
        var saved = known.Saved;
        // A database is made to start again whenever it stops: Always is its default.
        var restarts = saved.Text("deploy.restartPolicy") is not ("" or "always") || saved.IsSet("deploy.maxRestarts");
        var digest = known.Running ? new[] { known.Item.Deployment?.Source?.Digest, known.Newer?.CurrentDigest }.FirstOrDefault(one => !string.IsNullOrEmpty(one)) : null;
        var image = new SettingLine("Image", saved.Text("source.image")) { IsCode = true, Waits = saved.Waiting("source.image"), Copies = digest == null ? null : (digest, "Copy Digest") };
        // Servera writes the start command, so it always has one.
        return SettingGroup.Of([], (false, [AppSettings.Private(known)]), (image.Waits != null, [image]), (restarts, [.. AppSettings.Restarts(saved, database: true)]), (false, [AppSettings.Started(saved)]));
    }
}
