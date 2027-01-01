using System.Text.RegularExpressions;
using Servera.Core.Model;

namespace Servera.Core.Settings;

/// <summary>A public address of an app in one line: how it is, its name, and what is unusual about it.</summary>
/// <param name="Word">How it is: for the dot, and in words while it is short of live.</param>
/// <param name="Says">The same where it has to be said.</param>
/// <param name="Facts">"team only · 100/min · port 3000".</param>
/// <param name="Domain">Null for a port.</param>
public sealed record AddressLine(string Name, Word? Word, string Dot, Word? Says, string Facts, Domain? Domain = null)
{
    /// <summary>It is opened in a browser.</summary>
    public Uri? Url => Domain is { Opens: true } ? Domain.Url : null;

    /// <summary>What its button is called, where it needs a hand or some time.</summary>
    public string? Way => Domain == null || (!Domain.IsOff() && !Domain.IsProxyStuck()) ? null : Domain.ToMake() && Domain.Records is { Count: > 0 } ? "Set Up" : "Details";

    /// <summary>Alone at the end of a row they begin like a sentence.</summary>
    public string Alone => Facts == "" ? "" : char.ToUpperInvariant(Facts[0]) + Facts[1..];
}

/// <summary>What the DNS of a domain says, and what is to be done about it (<c>web/src/features/service/settings/domainAdvice.ts</c>).</summary>
public static partial class DomainWords
{
    /// <summary>So many of those that are well show at first; those that need a hand always do.</summary>
    private const int First = 8;

    /// <summary>The addresses of an app, and how many of them are held back.</summary>
    public static (IReadOnlyList<AddressLine> Lines, int More) Of(KnownSettings known, bool all)
    {
        var domains = known.Domains ?? [];
        Domain[] quiet = [.. domains.Where(one => !one.IsOff() && one.State() != "unchecked")];
        HashSet<Domain> folded = all || quiet.Length <= First + 2 ? [] : [.. quiet.Skip(First)];
        return ([.. domains.Where(one => !folded.Contains(one)).Select(Line), .. (known.Ports ?? []).Select(one => new AddressLine(
            one.Address, new("Open", known.Running ? Tone.Success : Tone.Neutral), known.Running ? "Open" : "Open, and nothing answers until the service runs", null, $"TCP · port {one.ApplicationPort}"))], folded.Count);
    }

    private static AddressLine Line(Domain domain)
    {
        var (state, until) = (domain.Condition(), domain.Dns?.CertExpiresAt is { } end ? $", certificate until {Format.Date(end)}" : "");
        // A local one works, as its name says.
        return new(domain.Hostname, domain.State() == "local" ? null : state, state.Label + until,
            domain.IsProxyStuck() ? new("Cloudflare proxy is off", Tone.Warning) : domain.IsOff() || domain.State() == "unchecked" ? state : null, domain.Facts(), domain);
    }

    private static string State(this Domain domain) => domain.Dns?.State ?? "unchecked";

    /// <summary>It works. Local is as far as a domain comes whose certificate is not a public one.</summary>
    private static bool IsSettled(this Domain domain) => domain.State() is "live" or "local";

    /// <summary>It needs a hand, or some time.</summary>
    public static bool IsOff(this Domain domain) => !domain.IsSettled() && domain.State() != "unchecked";

    /// <summary>It works, and yet the proxy is not back on.</summary>
    public static bool IsProxyStuck(this Domain domain) => domain.IsSettled() && domain.Cloudflare?.ProxyTrouble is { Length: > 0 };

    /// <summary>Its records are not there, or lead somewhere else.</summary>
    public static bool ToMake(this Domain domain) => domain.State() is "missing" or "elsewhere" or "proxied";

    /// <summary>How it is, in words: only live is the good state, and local is an address of this computer.</summary>
    public static Word Condition(this Domain domain) => domain.State() switch
    {
        "live" => new("Live", Tone.Success),
        "local" => new("On this computer only", Tone.Neutral),
        "unchecked" => new("Checking…", Tone.Neutral, Busy: true),
        _ => domain.Word!,
    };

    private static string Facts(this Domain domain) => string.Join(" · ", new[]
    {
        domain.Protected == true ? "team only" : null,
        domain.RateLimit is { } limit ? $"{Format.Count(limit.Requests)}/{limit.WindowSeconds switch { 1 => "s", 60 => "min", 3600 => "hr", var s => $"{s}s" }}" : null,
        domain.TargetPort is { } port ? $"port {port}" : null,
    }.OfType<string>());

    /// <summary>The zone its records are made in: "acme.dev" for "www.acme.dev" with the record "www".</summary>
    private static string Zone(this Domain domain) =>
        domain.Records is [{ Name: { Length: > 0 } name }, ..] && name != "@" && name.Length < domain.Hostname.Length ? domain.Hostname[(name.Length + 1)..] : domain.Hostname;

    /// <summary>What is to be done for it, or how it is when nothing is: one or two sentences.</summary>
    public static string Advice(this Domain domain)
    {
        var detail = domain.Dns?.Detail ?? "";
        // The resolver's own words, without the addresses of its sockets.
        if (detail.StartsWith("The DNS lookup failed", StringComparison.Ordinal)) return $"{Sockets().Replace(detail.TrimEnd('.'), ": ")}. Servera asks again by itself.";
        var records = domain.Records ?? [];
        // The row says already that there is none. On a network of its own nobody told Servera the address.
        if (domain.State() == "missing" && records.Count == 0) return $"Make an A record for {domain.Hostname} with this server’s address.";
        if (records.Count == 0 || domain.State() is not ("missing" or "elsewhere" or "unchecked")) return detail;
        var (many, inCloudflare) = (records.Count > 1, domain.Dns?.DnsHost == "Cloudflare");
        var place = inCloudflare ? "in Cloudflare" : $"where {domain.Zone()} is managed";
        var make = domain.State() == "elsewhere" ? $"Change its DNS record to {(many ? "these" : "this one")} {place}" : $"Make {(many ? "these DNS records" : "this DNS record")} {place}";
        // Behind the proxy its certificate cannot be issued.
        return $"{make}{(inCloudflare ? ", set to DNS only (grey cloud) until it is live" : "")}. Servera looks for {(many ? "them" : "it")} by itself.";
    }

    /// <summary>What a lookup found, without the dots DNS ends its names with.</summary>
    public static string? Found(this Domain domain) => domain.Dns?.Found is { Count: > 0 } found ? string.Join(" · ", found.Select(one => one.EndsWith('.') ? one[..^1] : one)) : null;

    /// <summary>It has records to make, and they are not there yet.</summary>
    public static bool Waits(this Domain domain) => domain.ToMake() || (domain.State() == "unchecked" && domain.Kind == "custom");

    /// <summary>Those to show: what Servera makes itself, or has found, needs nobody.</summary>
    public static IReadOnlyList<DnsRecord> Asked(this Domain domain) => (domain.Waits() && domain.Cloudflare != null) || domain.State() == "ready" ? [] : domain.Records ?? [];

    /// <summary>All there is to say of it.</summary>
    public static string Story(this Domain domain, DateTimeOffset now)
    {
        var (waits, cloudflare) = (domain.Waits(), domain.Cloudflare);
        List<string?> words =
        [
            waits && cloudflare != null ? "Its record is in Cloudflare. Public DNS shows it within a few minutes, and Servera looks for it by itself."
                // What to make is known, and not where it leads.
                : waits && domain.Records?.Any(one => one.Value.Contains(' ')) == true ? "Servera does not know this server’s public address."
                : domain.Advice(),
            domain.State() == "live" && domain.Dns?.CertExpiresAt is { } until ? $"It renews by itself before {Format.Date(until)}." : null,
        ];
        if (!waits && cloudflare is { AppliedAt: { } applied }) words.Add($"Its record was set up through Cloudflare {Format.Ago(applied, now)}{(cloudflare.Created?.Any(one => one.Proxied) == true ? ", proxied" : "")}.");
        if (cloudflare?.Proxy == true) words.Add(domain.IsSettled() || cloudflare.ProxyHeld == true ? $"Cloudflare’s proxy is not back on yet. {cloudflare.ProxyTrouble}".Trim() : "Cloudflare’s proxy goes back on once the domain is live.");
        return string.Join(' ', words.Where(one => !string.IsNullOrEmpty(one)));
    }

    [GeneratedRegex(": .*: ")]
    private static partial Regex Sockets();
}
