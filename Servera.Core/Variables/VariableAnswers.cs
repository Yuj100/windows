using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Servera.Core.Log;
using Servera.Core.Model;

namespace Servera.Core.Variables;

/// <summary>A variable as it is written: its value may lead to others.</summary>
/// <param name="Sealed">Deployments get its value, and nobody reads it again: it comes empty.</param>
public sealed record ListedVariable(string Key, string Value, bool Sealed = false);

/// <summary>What was done to one since the last deployment.</summary>
/// <param name="Change">"added", "edited" or "removed".</param>
/// <param name="By">Who did it, by name.</param>
public sealed record VariableChange(string Key, string Change, string? By = null, DateTimeOffset? At = null)
{
    [JsonIgnore]
    public bool Removed => Change == "removed";

    [JsonIgnore]
    public string Word => Change switch { "added" => "Added", "removed" => "Deleted", _ => "Edited" };

    /// <summary>Who did it and when, and what that means.</summary>
    public string Hint(DateTimeOffset now)
    {
        var by = string.Join(", ", new[] { By is { Length: > 0 } ? By : null, At is { } at ? Format.Ago(at, now) : null }.OfType<string>());
        return by == "" ? "Not deployed yet" : $"{by}, not deployed yet";
    }
}

/// <summary>One that an extension added, and only the extension changes.</summary>
/// <param name="Live">What runs has it already.</param>
public sealed record ExtensionVariable(string Key, string Extension, Guid ExtensionId, bool Live = false);

/// <summary>What a service gets: <c>GET /services/{id}/variables</c>.</summary>
/// <param name="Resolved">What each of them is in the end, without the ones nobody may read.</param>
/// <param name="Sealed">Those: the sealed ones, and the ones that lead to one.</param>
/// <param name="Warnings">What the server could not follow, in its words.</param>
/// <param name="Provided">The names of those that Servera gives to it.</param>
/// <param name="Public">The names of those a page may show. An installation from before ADR 0105, which opens no pages, has no list.</param>
/// <param name="Port">Where Servera asks it.</param>
public sealed record ServiceVariables(
    IReadOnlyList<ListedVariable> Variables, IReadOnlyDictionary<string, string>? Resolved = null, IReadOnlyList<string>? Sealed = null,
    IReadOnlyList<string>? Warnings = null, IReadOnlyList<string>? Provided = null, IReadOnlyList<ExtensionVariable>? Extensions = null,
    IReadOnlyList<string>? Public = null, int? Port = null);

/// <summary>What waits for a deployment: <c>GET /services/{id}/changes</c>.</summary>
/// <param name="VariablesRestorable">What runs still has those that were deleted, so they can be put back.</param>
public sealed record WaitingVariables(IReadOnlyList<VariableChange>? Variables = null, bool VariablesRestorable = false);

/// <summary>A service, and the names of its variables that others can lead to.</summary>
public sealed record ReferenceScope(
    Guid Id, string Name, string Slug, string Kind, string? Template = null, string? Icon = null, string? SourceType = null, string? Image = null,
    IReadOnlyList<string>? Own = null, IReadOnlyList<string>? Provided = null);

/// <summary>What was deleted and is still kept: <c>GET /deleted</c>.</summary>
public sealed record DeletedThings(IReadOnlyList<DeletedThing>? Items = null);

/// <param name="Kind">"service" or "project".</param>
public sealed record DeletedThing(Guid Id, string Kind, string Name, Guid? ProjectId = null);

/// <summary>The variables of a service, and what they lead to. What the installation cannot answer it says as a <see cref="LogUnread"/>.</summary>
public sealed class VariableSource(HttpClient http, Guid project, Guid service, Guid? environment)
{
    public Task<ServiceVariables> Variables(CancellationToken stop = default) => Get($"services/{service}/variables?{In}", Answers.Default.ServiceVariables, stop);

    public Task<WaitingVariables> Waiting(CancellationToken stop = default) => Get($"services/{service}/changes?{In}", Answers.Default.WaitingVariables, stop);

    public Task<References> References(CancellationToken stop = default) => Get($"projects/{project}/references?{In}", Answers.Default.References, stop);

    /// <summary>What the project's services were called that were deleted.</summary>
    public async Task<IReadOnlyList<string>> Deleted(CancellationToken stop = default) =>
        [.. ((await Get("deleted", Answers.Default.DeletedThings, stop)).Items ?? []).Where(one => one.Kind == "service" && one.ProjectId == project).Select(one => one.Name)];

    private string In => LogSource.Of([("environment", environment?.ToString())]);

    private async Task<T> Get<T>(string address, JsonTypeInfo<T> type, CancellationToken stop) where T : class =>
        (await LogSource.Get(http, address, answer => answer.Deserialize(type) ?? throw new JsonException(), stop))!;
}
