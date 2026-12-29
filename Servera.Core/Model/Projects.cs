using System.Text.Json.Serialization;

namespace Servera.Core.Model;

/// <summary>A project as the list of them has it: <c>GET /projects</c>.</summary>
/// <param name="Preview">The services of the environment it opens with, as its card draws them.</param>
/// <param name="Connections">Which of them uses which.</param>
public sealed record ProjectSummary(
    Guid Id, string Name, Guid? WorkspaceId, bool? Favorite, DateTimeOffset? UpdatedAt, int Services, int Running, int Failing, int Deploying,
    IReadOnlyList<EnvironmentSummary>? Environments, IReadOnlyList<ServicePreview>? Preview, IReadOnlyList<Connection>? Connections)
{
    /// <summary>When something last happened in it: its newest deployment, or its own last change.</summary>
    [JsonIgnore]
    public DateTimeOffset LastActivity => (Preview ?? []).Select(one => one.At).Append(UpdatedAt).Max() ?? DateTimeOffset.MinValue;
}

/// <param name="Preview">It is a pull request's.</param>
public sealed record EnvironmentSummary(Guid Id, string Name, int Services, int Running, int Failing, int Deploying, bool? Preview);

/// <param name="Status">Its newest deployment's.</param>
/// <param name="Volume">It keeps a volume, which hangs under its card.</param>
public sealed record ServicePreview(
    Guid Id, string Name, string Kind, string? Template, string? Icon, string? SourceType, string? Image, string? Status, DateTimeOffset? At,
    double? CanvasX, double? CanvasY, bool? Volume, ServiceState? State)
{
    /// <summary>How it is. An installation from before the server said so leaves it to its newest deployment.</summary>
    [JsonIgnore]
    public Word Word => State != null ? State.Word : Status switch
    {
        null or "" => Words.Service("none"),
        "active" => Words.Service("online"),
        "removed" => Words.Service("stopped"),
        "failed" or "crashed" => Words.Service("down"),
        _ => Words.Deployment(Status),
    };
}

public static class Projects
{
    /// <summary>Favorites first, then what was worked on last.</summary>
    public static IEnumerable<ProjectSummary> ByUse(this IEnumerable<ProjectSummary> projects) =>
        projects.OrderByDescending(one => one.Favorite == true).ThenByDescending(one => one.LastActivity);

    /// <summary>
    /// The order they stood in while someone looks, so that a deployment moves none from under a pointer: what was not there
    /// yet comes last, and a star still moves its project at once.
    /// </summary>
    public static IReadOnlyList<ProjectSummary> Held(this IEnumerable<ProjectSummary> projects, IReadOnlyList<Guid> order) =>
        [.. projects.ByUse().OrderByDescending(one => one.Favorite == true).ThenBy(one => order.IndexOf(one.Id) is var at and >= 0 ? at : order.Count)];

    private static int IndexOf(this IReadOnlyList<Guid> order, Guid id)
    {
        for (var i = 0; i < order.Count; i++) { if (order[i] == id) return i; }
        return -1;
    }
}
