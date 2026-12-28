using Servera.Core.Model;

namespace Servera.Core.Map;

public enum LineTone { Quiet, Work, Change, Warning, Danger }

/// <summary>The one thing to know about a service now.</summary>
public sealed record CardLine(string Text, LineTone Tone);

/// <summary>The mark of what a service is: a logo that comes with the app, or a plain icon.</summary>
public enum CardMark { Box, Code, Database, Bucket, Globe, Repository, Docker, Nginx, Postgres, Redis }

/// <summary>What a service's card shows, and nothing else.</summary>
/// <param name="Off">Nothing runs: it steps back.</param>
/// <param name="Pulse">The requests it answered in each minute of the last hour.</param>
public sealed record CardFace(Guid Id, string Name, CardMark Mark, Word Word, CardLine? Line, bool Off, string? Disk, IReadOnlyList<double>? Pulse)
{
    public bool Trouble => Line?.Tone is LineTone.Danger or LineTone.Warning;

    /// <summary>What a screen reader says.</summary>
    public string Spoken => string.Join(", ", new[] { Name, Word.Label, Line?.Text == Word.Label ? null : Line?.Text }.Where(part => part != null));

    public static CardFace Of(CanvasService item, IReadOnlyList<double>? pulse = null)
    {
        var state = item.State ?? new("none", null, null, null);
        var word = state.Word;
        return new(
            item.Service.Id, item.Service.Name, MarkOf(item.Service.Kind, item.Service.Template, item.Service.Icon, item.Config?.Source?.Type, item.Config?.Source?.Image), word, LineOf(item, state, word), !word.Busy && state.Is is "none" or "stopped",
            item.Volumes is [var disk, ..] ? disk.Name ?? "Volume" : null, state.Serves ? pulse : null);
    }

    /// <summary>
    /// What the service is doing, what is wrong with it, what a person should see to, what waits for a deploy, how it is
    /// reached: the first of these there is. A healthy one without an address says nothing.
    /// </summary>
    private static CardLine? LineOf(CanvasService item, ServiceState state, Word word)
    {
        if (word.Busy) return new(word.Label, LineTone.Work);
        if (state.Is == "down") return new(word.Label, LineTone.Danger);
        if (item.Attention?.FirstOrDefault(one => one.Broken == true) is { } lost) return new(lost.Title, LineTone.Danger);
        if (state.LastFailed == true)
        {
            var said = state.LastHeld == true ? Words.LastHeld : Words.LastFailed;
            return new(char.ToUpperInvariant(said.Label[0]) + said.Label[1..], state.LastHeld == true ? LineTone.Warning : LineTone.Danger);
        }
        // Nobody can say whether the rest is still so.
        if (state.Is == "unknown") return new(word.Label, LineTone.Quiet);
        if (item.Attention?.FirstOrDefault(one => one.Idea != true) is { } need) return new(need.Title, LineTone.Warning);
        if (item.Pending > 0) return new(item.Pending == 1 ? "1 change" : $"{Format.Count(item.Pending)} changes", LineTone.Change);
        // One that rests answers, but says why it takes a moment.
        if (!state.Serves || state.Is is "asleep" or "idle") return new(word.Label, LineTone.Quiet);
        return item.Primary is { } domain ? new(domain.Hostname, LineTone.Quiet) : null;
    }

    /// <summary>As the dashboard's <c>ServiceIcon</c> chooses it: a known name's logo, else what its source is.</summary>
    public static CardMark MarkOf(string kind, string? template, string? icon, string? source, string? image)
    {
        if (kind == "bucket") return CardMark.Bucket;
        if ((Logo(template) ?? Logo(icon)) is { } known) return known;
        if (source == "image" && (image ?? "").ToLowerInvariant().Split('@')[0].Split(':')[0].Split('/').Select(ImageLogo).FirstOrDefault(mark => mark != null) is { } logo) return logo;
        if (kind == "database") return CardMark.Database;
        return source switch
        {
            "repo" => CardMark.Repository,
            "image" => CardMark.Docker,
            "code" => CardMark.Code,
            "http" => CardMark.Globe,
            _ => CardMark.Box,
        };
    }

    private static CardMark? Logo(string? name) => name switch
    {
        "postgres" => CardMark.Postgres,
        "redis" or "valkey" => CardMark.Redis,
        "nginx" => CardMark.Nginx,
        _ => null,
    };

    private static CardMark? ImageLogo(string part) =>
        part.Contains("postgres") ? CardMark.Postgres : part.Contains("redis") || part.Contains("valkey") ? CardMark.Redis : part.Contains("nginx") ? CardMark.Nginx : null;
}
