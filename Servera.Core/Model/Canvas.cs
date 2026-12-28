using System.Text.Json.Serialization;

namespace Servera.Core.Model;

/// <summary>A project's services and who uses whom: <c>GET /projects/{id}/canvas</c>.</summary>
public sealed record Canvas(IReadOnlyList<CanvasService> Services, IReadOnlyList<Connection>? Connections);

/// <summary><c>From</c> reads a variable that <c>To</c> provides.</summary>
public sealed record Connection(Guid From, Guid To);

public sealed record CanvasService(
    Service Service, ServiceConfig? Config, ServiceState? State, IReadOnlyList<Domain>? Domains, IReadOnlyList<Volume>? Volumes,
    IReadOnlyList<Attention>? Attention, bool? SettingsChanged, bool? VariablesChanged, int? Changes)
{
    /// <summary>How many changes wait for the next deploy.</summary>
    [JsonIgnore]
    public int Pending
    {
        get
        {
            int settings = SettingsChanged == true ? 1 : 0, variables = VariablesChanged == true ? 1 : 0;
            return settings + variables > 0 ? Math.Max(Changes ?? 0, settings + variables) : 0;
        }
    }

    /// <summary>
    /// The address on its card: own domains that work, then generated ones that work, then the rest, in the order they were
    /// added otherwise.
    /// </summary>
    [JsonIgnore]
    public Domain? Primary => (Domains ?? []).OrderBy(d => (d.Kind == "custom" ? 0 : 1) + (d.Serves ? 0 : 2)).FirstOrDefault(d => !d.Hostname.StartsWith("*.", StringComparison.Ordinal));
}

public sealed record Service(Guid Id, string Name, string Kind, string? Template, string? Icon, double? CanvasX, double? CanvasY);

public sealed record ServiceConfig(ServiceSource? Source);

public sealed record ServiceSource(string? Type, string? Repo, string? Image);

/// <summary>How a service is, as the server says it: no screen works this out for itself.</summary>
/// <param name="Doing">What a newer deployment is doing, if one is on its way.</param>
public sealed record ServiceState(string Is, string? Doing, bool? LastFailed, bool? LastHeld)
{
    /// <summary>Whoever uses it gets an answer.</summary>
    [JsonIgnore]
    public bool Serves => Is is "online" or "scheduled" or "idle" or "asleep";

    /// <summary>What a newer deployment is doing, or how the service is.</summary>
    [JsonIgnore]
    public Word Word => Doing is { Length: > 0 } doing ? Words.Deployment(doing) : Words.Service(Is);
}

public sealed record Domain(string Hostname, string? Kind, DomainDns? Dns)
{
    [JsonIgnore]
    public bool Serves => Dns?.State is "live" or "local" or "proxied";
}

public sealed record DomainDns(string? State);

public sealed record Volume(Guid? Id, string? Name, string? MountPath);

/// <summary>What works but needs a person.</summary>
public sealed record Attention(string Title, bool? Broken, bool? Idea);

/// <summary>One line for each service: <c>GET /projects/{id}/observability</c>.</summary>
public sealed record Observed(IReadOnlyList<ObservedLine>? Series);

public sealed record ObservedLine(string Id, IReadOnlyList<double?>? Values);

[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(Canvas))]
[JsonSerializable(typeof(Observed))]
[JsonSerializable(typeof(IReadOnlyList<ProjectSummary>))]
[JsonSerializable(typeof(Need))]
[JsonSerializable(typeof(Fact))]
[JsonSerializable(typeof(Me))]
public sealed partial class Answers : JsonSerializerContext;
