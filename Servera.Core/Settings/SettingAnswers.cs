using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Servera.Core.Log;
using Servera.Core.Model;
using Servera.Core.Variables;

namespace Servera.Core.Settings;

/// <summary>A server: <c>GET /nodes</c>.</summary>
/// <param name="BuildServer">It builds for the others (ADR 0120).</param>
public sealed record ServerName(Guid Id, string Name, bool? BuildServer = null);

/// <summary>What runs a function: <c>GET /functions/runtimes</c>.</summary>
public sealed record Runtime(string Key, string Name);

/// <summary>A logo a service can have: <c>GET /stacks</c>.</summary>
public sealed record Logo(string Icon, string Name);

/// <summary>The accounts images are pulled with: <c>GET /workspaces/{id}/registries</c>.</summary>
public sealed record Registries([property: JsonPropertyName("registries")] IReadOnlyList<RegistryAccount>? Accounts = null)
{
    /// <summary>
    /// The one an image is pulled with: that of the longest beginning of its name (<c>web/src/lib/registries.ts</c>). A public image
    /// needs none.
    /// </summary>
    public RegistryAccount? For(string image)
    {
        var name = image.Trim().ToLowerInvariant().Split('@')[0];
        if (name.LastIndexOf(':') is var colon && colon > name.LastIndexOf('/')) name = name[..colon];
        var parts = name.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var named = parts.Length > 1 && (parts[0].AsSpan().ContainsAny('.', ':') || parts[0] == "localhost");
        var domain = named && parts[0] is not ("index.docker.io" or "registry-1.docker.io" or "registry.hub.docker.com") ? parts[0] : "docker.io";
        var path = string.Join('/', named ? parts[1..] : parts);
        if (path == "") return null;
        if (domain == "docker.io" && !path.Contains('/')) path = $"library/{path}";
        return Accounts?.Where(one => $"{domain}/{path}/".StartsWith($"{one.Registry}/", StringComparison.Ordinal)).MaxBy(one => one.Registry.Length);
    }
}

public sealed record RegistryAccount(string Registry, string Username);

/// <summary>A newer image of the tag that runs: <c>GET /projects/{id}/image-updates</c>.</summary>
public sealed record NewerImage(
    Guid ServiceId, string? CurrentDigest = null, string? CurrentVersion = null, string? LatestDigest = null, string? LatestVersion = null, DateTimeOffset? FoundAt = null)
{
    /// <summary>"1.2 → 1.3", or what the newer one is called.</summary>
    public string Change => (CurrentVersion, LatestVersion) switch
    {
        ({ Length: > 0 } from, { Length: > 0 } to) when from != to => $"{from} → {to}",
        (_, { Length: > 0 } to) => to,
        _ => Short(LatestDigest ?? ""),
    };

    /// <summary>"sha256:bed062421302": a digest as people read it.</summary>
    private static string Short(string digest) => digest.Split(':', 2) is [var kind, { Length: > 12 } rest] ? $"{kind}:{rest[..12]}" : digest;
}

/// <summary>What is known of a service whose settings are shown. What has not come yet is null, and what could not be read says why.</summary>
public sealed record KnownSettings(CanvasService Item, SavedSettings Saved)
{
    public DateTimeOffset Now { get; init; }

    /// <summary>There is room for things side by side.</summary>
    public bool Wide { get; init; } = true;

    /// <summary>What its environment is called, and whether that is the one of a pull request.</summary>
    public string? Environment { get; init; }
    public bool Preview { get; init; }

    /// <summary>The database it follows, by name.</summary>
    public string? Original { get; init; }

    public IReadOnlyList<ServerName>? Servers { get; init; }
    public string? ServersUnread { get; init; }
    public IReadOnlyList<Runtime>? Runtimes { get; init; }
    public IReadOnlyList<Logo>? Logos { get; init; }
    public Registries? Registries { get; init; }
    public NewerImage? Newer { get; init; }

    public IReadOnlyList<Domain>? Domains { get; init; }
    public string? DomainsUnread { get; init; }
    public IReadOnlyList<TcpProxy>? Ports { get; init; }
    public string? PortsUnread { get; init; }

    /// <summary>What it gets: whoever may not read that knows no less of its settings.</summary>
    public ServiceVariables? Variables { get; init; }

    public AlertList? Alerts { get; init; }
    public string? AlertsUnread { get; init; }

    public DatabaseVersion? Version { get; init; }
    public string? VersionUnread { get; init; }
    public IReadOnlyList<DatabaseExtension>? Extensions { get; init; }
    public string? ExtensionsUnread { get; init; }
    public Standby? Standby { get; init; }
    public string? StandbyUnread { get; init; }
    public PasswordReset? Reset { get; init; }

    /// <summary>The newest deployment: the one on its way, or else the one that runs.</summary>
    public Deployment? Latest => Item.Next ?? Item.Deployment;

    /// <summary>It runs, and can be asked.</summary>
    public bool Running => Item.Deployment?.Status == "active";

    public bool IsDatabase => Item.Service.Kind == "database";

    /// <summary>The settings that wait are told by those of the newest deployment.</summary>
    public static JsonElement? Deployed(CanvasService item) => (item.Next ?? item.Deployment) is { Status: not "removed", Config.All: { } all } ? all : null;

    /// <summary>It only sends a request (ADR 0118): nothing of it listens or takes memory. A folder deployed over it runs like any other.</summary>
    public bool OnlySends => Saved.Text("source.type") == "http" && Item.Deployment?.Source?.Upload is null or "";
}

/// <summary>Where a service's settings are read, and all that stands beside them. What the installation cannot answer it says as a <see cref="LogUnread"/>.</summary>
public sealed class SettingSource(HttpClient http, Guid project, Guid service, Guid? environment)
{
    /// <summary>As they are saved, which this app knows by their paths.</summary>
    /// <param name="deployed">Those of the newest deployment.</param>
    public async Task<SavedSettings> Config(JsonElement? deployed, CancellationToken stop = default) => (await LogSource.Get(http, Of("config"), answer => new SavedSettings(answer.Clone(), deployed), stop))!;

    public Task<IReadOnlyList<Domain>> Domains(CancellationToken stop = default) => Get(Of("domains"), Answers.Default.IReadOnlyListDomain, stop);

    public Task<IReadOnlyList<TcpProxy>> Ports(CancellationToken stop = default) => Get(Of("tcp-proxies"), Answers.Default.IReadOnlyListTcpProxy, stop);

    public Task<AlertList> Alerts(CancellationToken stop = default) => Get(Of("monitors"), Answers.Default.AlertList, stop);

    public Task<ServiceVariables> Variables(CancellationToken stop = default) => Get(Of("variables"), Answers.Default.ServiceVariables, stop);

    public Task<IReadOnlyList<ServerName>> Servers(CancellationToken stop = default) => Get("nodes", Answers.Default.IReadOnlyListServerName, stop);

    public Task<IReadOnlyList<Runtime>> Runtimes(CancellationToken stop = default) => Get("functions/runtimes", Answers.Default.IReadOnlyListRuntime, stop);

    public Task<IReadOnlyList<Logo>> Logos(CancellationToken stop = default) => Get("stacks", Answers.Default.IReadOnlyListLogo, stop);

    public Task<Registries> Registries(Guid workspace, CancellationToken stop = default) => Get($"workspaces/{workspace}/registries", Answers.Default.Registries, stop);

    /// <summary>What is newer than the image it runs; null where nothing is.</summary>
    public async Task<NewerImage?> Newer(CancellationToken stop = default) => (await Get($"projects/{project}/image-updates?{In}", Answers.Default.IReadOnlyListNewerImage, stop)).FirstOrDefault(one => one.ServiceId == service);

    public Task<DatabaseVersion> Version(CancellationToken stop = default) => Get(Of("database/version"), Answers.Default.DatabaseVersion, stop);

    public Task<IReadOnlyList<DatabaseExtension>> Extensions(CancellationToken stop = default) => Get(Of("database/extensions"), Answers.Default.IReadOnlyListDatabaseExtension, stop);

    public Task<PasswordReset> Reset(CancellationToken stop = default) => Get(Of("database/password-rotation"), Answers.Default.PasswordReset, stop);

    public Task<Standby> Standby(CancellationToken stop = default) => Get(Of("standby"), Answers.Default.Standby, stop);

    private string In => LogSource.Of([("environment", environment?.ToString())]);

    private string Of(string what) => $"services/{service}/{what}?{In}";

    private async Task<T> Get<T>(string address, JsonTypeInfo<T> type, CancellationToken stop) where T : class =>
        (await LogSource.Get(http, address, answer => answer.Deserialize(type) ?? throw new JsonException(), stop))!;
}
