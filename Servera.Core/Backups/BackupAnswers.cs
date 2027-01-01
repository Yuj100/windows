using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Servera.Core.Log;
using Servera.Core.Model;

namespace Servera.Core.Backups;

/// <summary>How a service is backed up. What is left out is as Servera does it by itself.</summary>
/// <param name="Schedule">Cron, in UTC; without one it is not backed up by itself.</param>
/// <param name="Pitr">False turns point-in-time recovery of a PostgreSQL off.</param>
/// <param name="PitrDays">So far back any second can be chosen.</param>
/// <param name="DrillIntervalDays">How often a restore is tested; below zero, never.</param>
public sealed record BackupRules(string? Schedule = null, int? RetentionDays = null, bool? Pitr = null, int? PitrDays = null, int? DrillIntervalDays = null)
{
    [JsonIgnore]
    public bool Scheduled => !string.IsNullOrWhiteSpace(Schedule);
}

/// <summary>One backup: <c>GET /services/{id}/backups</c>, the newest first.</summary>
/// <param name="Kind">"logical", or "base": the full copy that point-in-time recovery starts from, which is none to choose.</param>
/// <param name="StatusDetail">Why it failed, or what was not copied whole.</param>
/// <param name="Trigger">What began it: the schedule, a person, or Servera before it changed something.</param>
/// <param name="OffsiteStatus">How its copy in the storage elsewhere is: "uploaded", "pending", "failed", or "none".</param>
public sealed record KeptBackup(
    string Id, string Kind, string Status, DateTimeOffset CreatedAt, DateTimeOffset? FinishedAt = null, string? StatusDetail = null, string? Trigger = null,
    double? SizeBytes = null, string? OffsiteStatus = null, DateTimeOffset? OffsiteAt = null, string? OffsiteDetail = null)
{
    /// <summary>One that people restore.</summary>
    [JsonIgnore]
    public bool Own => Kind != "base";

    [JsonIgnore]
    public bool Running => Status is "running" or "pending";

    [JsonIgnore]
    public bool Good => Status == "succeeded";

    [JsonIgnore]
    public bool Failed => Status == "failed";

    /// <summary>Why it was made, when not by the schedule.</summary>
    [JsonIgnore]
    public string? Why => Trigger switch
    {
        "manual" => "Manual",
        "pre-restore" => "Before a restore",
        "pre-import" => "Before an import",
        "pre-delete" => "Before a delete",
        "pre-move" => "Before a move",
        "pre-upgrade" => "Before an upgrade",
        _ => null,
    };
}

/// <summary>From when a database can be brought back, besides its backups: <c>GET /services/{id}/recovery</c>.</summary>
/// <param name="Pitr">It can go back to any second.</param>
/// <param name="PitrSetting">It is meant to.</param>
/// <param name="Archiving">PostgreSQL: whether what runs keeps its log.</param>
/// <param name="Earliest">The first second there is.</param>
/// <param name="WholeSince">Where the log is whole again after a gap, when it reaches back less far than it is set to for that.</param>
/// <param name="Binlog">MySQL and MariaDB: their log.</param>
/// <param name="Offsite">There is a storage elsewhere for copies.</param>
/// <param name="WalShipping">How PostgreSQL's log is copied there.</param>
/// <param name="Restore">What is being brought back now, or how the last time ended.</param>
public sealed record RecoveryState(
    bool Pitr = false, bool? PitrSetting = null, bool? Archiving = null, DateTimeOffset? Earliest = null, DateTimeOffset? WholeSince = null,
    ChangeLog? Binlog = null, bool Offsite = false, LogCopies? WalShipping = null, Restoring? Restore = null);

/// <param name="Latest">The last change in it.</param>
/// <param name="ShippedAt">When it was last copied.</param>
public sealed record ChangeLog(bool? Enabled = null, DateTimeOffset? Latest = null, DateTimeOffset? ShippedAt = null, string? Error = null);

public sealed record LogCopies(DateTimeOffset? LastShippedAt = null, string? LastError = null);

/// <param name="Kind">"backup", "moment" or "import".</param>
/// <param name="Short">The new database ends before the moment that was chosen, and where.</param>
public sealed record Restoring(string Kind, DateTimeOffset StartedAt, DateTimeOffset? To = null, DateTimeOffset? FinishedAt = null, string? Error = null, bool? Short = null, DateTimeOffset? Reached = null);

/// <summary>A backup that was brought back into a database of its own, to see that it can be: <c>GET /services/{id}/backups/drills</c>.</summary>
public sealed record RestoreTest(string Id, string Status, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt = null, string? Detail = null, int? Tables = null, long? Rows = null, double? DurationMs = null)
{
    [JsonIgnore]
    public bool Running => Status == "running";

    [JsonIgnore]
    public bool Failed => Status == "failed";

    /// <summary>What was counted in it: "28 tables, 1,330 rows", "5 keys"; null where nothing was.</summary>
    /// <param name="engine">What the database speaks, which says what it is made of.</param>
    public string? Counted(string? engine)
    {
        var (thing, item) = engine switch { "mongo" => ("collection", "document"), "redis" => ("database", "key"), _ => ("table", "row") };
        var words = string.Join(", ", new[] { engine != "redis" && Tables > 0 ? Format.Plural(Tables.Value, thing) : null, Rows > 0 ? Format.Plural(Rows.Value, item) : null }.OfType<string>());
        return words == "" ? null : words;
    }
}

/// <summary>A server: <c>GET /nodes</c>.</summary>
/// <param name="LastSeenAt">Only the installation's admins are told.</param>
public sealed record BackupServer(Guid Id, string Name, DateTimeOffset? LastSeenAt = null);

/// <summary>What is kept of a database. What the installation cannot answer it says as a <see cref="LogUnread"/>.</summary>
public sealed class BackupSource(HttpClient http, Guid service, Guid? environment)
{
    public Task<IReadOnlyList<KeptBackup>> Backups(CancellationToken stop = default) => Get(Of("backups"), Answers.Default.IReadOnlyListKeptBackup, stop);

    public Task<RecoveryState> Recovery(CancellationToken stop = default) => Get(Of("recovery"), Answers.Default.RecoveryState, stop);

    public Task<IReadOnlyList<RestoreTest>> Tests(CancellationToken stop = default) => Get(Of("backups/drills"), Answers.Default.IReadOnlyListRestoreTest, stop);

    public async Task<BackupServer?> Server(Guid id, CancellationToken stop = default) => (await Get("nodes", Answers.Default.IReadOnlyListBackupServer, stop)).FirstOrDefault(one => one.Id == id);

    private string Of(string what) => $"services/{service}/{what}?{LogSource.Of([("environment", environment?.ToString())])}";

    private async Task<T> Get<T>(string address, JsonTypeInfo<T> type, CancellationToken stop) where T : class =>
        (await LogSource.Get(http, address, answer => answer.Deserialize(type) ?? throw new JsonException(), stop))!;
}
