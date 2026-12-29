using System.Text.Json;
using System.Text.Json.Serialization;

namespace Servera.Core.Model;

/// <summary>The one list of what needs a person: <c>GET /needs</c>.</summary>
/// <param name="State">fine, needs or unknown.</param>
/// <param name="Facts">What makes "All fine" true.</param>
public sealed record NeedsList(string State, int Count, IReadOnlyList<Need> Rows, IReadOnlyList<Fact> Facts)
{
    /// <summary>What the bar says of it.</summary>
    public Word Word => Words.Needs(State, Count, Rows.Any(one => one.Rank == "broken"));

    /// <summary>At most one thing worth doing, and none while there is trouble.</summary>
    public Need? Idea => State == "fine" ? Rows.FirstOrDefault(one => one.Rank == "idea") : null;

    /// <summary>How much traffic there is does not make it true, unless that cannot be told.</summary>
    public IEnumerable<Fact> Proof => Facts.Where(one => one.Id != "requests" || !one.Fresh);

    /// <summary>What is broken before what waits, and in a project its own before the others.</summary>
    public IEnumerable<Need> Troubles(Guid? project) =>
        Rows.Where(one => one.Rank is "broken" or "waiting").OrderBy(one => one.Rank == "broken" ? 0 : 1).ThenBy(one => project != null && one.ProjectId == project ? 0 : 1);

    /// <summary>
    /// Reads the answer. A row it cannot read, of a newer server, is left out: the trouble in the others is still said. An
    /// answer that is no list at all is a failure, and not "All fine".
    /// </summary>
    public static NeedsList Read(string answer)
    {
        using var file = JsonDocument.Parse(answer);
        var root = file.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("state", out var state) || !root.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("not a list of what needs someone");
        }
        var facts = root.TryGetProperty("facts", out var found) && found.ValueKind == JsonValueKind.Array ? found.EnumerateArray().ToList() : [];
        return new(
            state.GetString() ?? "unknown", root.TryGetProperty("count", out var count) && count.TryGetInt32(out var n) ? n : 0,
            [.. rows.EnumerateArray().Select(NeedOf).OfType<Need>()], [.. facts.Select(FactOf).OfType<Fact>()]);

        static Need? NeedOf(JsonElement row)
        {
            try { return row.Deserialize(Answers.Default.Need) is { Id: not null, Rank: not null, Title: not null, Action.Url: not null } need ? need : null; }
            // One that names no project it knows is still trouble.
            catch (JsonException e) when (e.Path == "$.projectId")
            {
                var plain = System.Text.Json.Nodes.JsonObject.Create(row)!;
                plain.Remove("projectId");
                return NeedOf(JsonDocument.Parse(plain.ToJsonString()).RootElement);
            }
            catch (JsonException) { return null; }
        }

        static Fact? FactOf(JsonElement row)
        {
            try { return row.Deserialize(Answers.Default.Fact) is { Id: not null, Text: not null } fact ? fact : null; }
            catch (JsonException) { return null; }
        }
    }
}

/// <param name="Rank">broken, waiting or idea.</param>
/// <param name="At">What happened at one moment, when; <paramref name="AtAbout"/>: not known to the second.</param>
public sealed record Need(string Id, string Rank, string Title, string? Detail, string? Where, DateTimeOffset? Since, DateTimeOffset? At, bool? AtAbout, Guid? ProjectId, NeedAction Action)
{
    /// <summary>The sentence, and for one event its time: "14 tables disappeared from postgres at 14:02".</summary>
    public string Says(DateTimeOffset now) => At is { } at ? $"{Title} {Format.At(at, now, AtAbout == true)}" : Title;

    /// <summary>Why, and what it is in, on one quiet line; the open project need not be named.</summary>
    public string Quiet(Guid? open)
    {
        var where = ProjectId != null && ProjectId == open && Where != null ? string.Join(" · ", Where.Split(" · ").Skip(1)) : Where;
        return string.Join(" ·\u00A0", new[] { Detail?.EndsWith('.') == true ? Detail[..^1] : Detail, where }.Where(part => !string.IsNullOrEmpty(part)));
    }
}

/// <param name="Url">The place in the dashboard where it is mended.</param>
public sealed record NeedAction(string Label, string Url)
{
    [JsonIgnore]
    public Place? Leads => Place.Of(Url);
}

/// <param name="Fresh">One that is too old proves nothing: it says when it was last seen.</param>
public sealed record Fact(string Id, string Text, bool Fresh, DateTimeOffset? At)
{
    public string Says(DateTimeOffset now) => Fresh || At == null ? Text : $"{Text}, last seen {Format.Ago(At.Value, now)}";
}
