using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Servera.Core.Log;
using Servera.Core.Model;

namespace Servera.Core.Data;

/// <summary>A table or a view of a database: <c>GET /services/{id}/database/tables</c>.</summary>
public sealed record DataTable(string Schema, string Name, string Kind = "table")
{
    /// <summary>As the server and an address name it: "public.orders".</summary>
    [JsonIgnore]
    public string Id => $"{Schema}.{Name}";

    /// <summary>What it is, where that is no plain table.</summary>
    [JsonIgnore]
    public string? Word => Kind switch { "view" or "materialized" => "view", "foreign" => "foreign", _ => null };

    /// <summary>The one a first visit opens: not a tool's own, which begin with an underscore and come first.</summary>
    public static DataTable? First(IReadOnlyList<DataTable> all) => all.FirstOrDefault(one => !one.Name.StartsWith('_')) ?? all.FirstOrDefault();
}

/// <param name="Generated">The database works it out.</param>
public sealed record DataColumn(string Name, string? Type = null, bool? Nullable = null, string? Default = null, bool? Pk = null, bool? Generated = null)
{
    /// <summary>What holds for it, besides its name and type: "Not NULL · default now()".</summary>
    [JsonIgnore]
    public string Facts
    {
        get
        {
            var all = string.Join(" · ", new[] { Pk == true ? "primary key" : Nullable == false ? "not NULL" : null, Generated == true ? "generated" : Default is { } value ? $"default {value}" : null }.OfType<string>());
            return all == "" ? "" : char.ToUpperInvariant(all[0]) + all[1..];
        }
    }
}

/// <summary>Some rows of a table: <c>GET /services/{id}/database/rows</c>. Their values are text, and long ones are cut.</summary>
/// <param name="Cut">Where those are, by row and column.</param>
/// <param name="Total">How many rows there are. A count that took too long is an estimate for the whole table.</param>
public sealed record RowsPage(IReadOnlyList<DataColumn> Columns, IReadOnlyList<IReadOnlyList<string?>> Rows, IReadOnlyList<IReadOnlyList<int>>? Cut = null, long Total = 0, bool Exact = true);

/// <summary>A key or a value of a Redis: its text, or what kind of bytes it is.</summary>
public sealed record KeyValue(string Kind, long Bytes, string? Text = null, string? Mime = null, string? Base64 = null)
{
    /// <summary>Bytes that are no text, in words: "PNG image · 24 KB".</summary>
    [JsonIgnore]
    public string Words => $"{Mime switch { "image/png" => "PNG image", "image/jpeg" => "JPEG image", "image/gif" => "GIF image", "image/webp" => "WebP image", "application/gzip" => "gzip archive", "application/pdf" => "PDF", _ => "Binary" }} · {Format.Bytes(Bytes)}";
}

/// <param name="Ttl">So many milliseconds until it goes, or -1.</param>
public sealed record DataKey(KeyValue Key, string Hex, string Type, long Ttl = -1);

/// <summary>Some keys, in no order: <c>GET /services/{id}/database/keys</c>.</summary>
/// <param name="Cursor">Where the next ones are read from; "0" at the end.</param>
/// <param name="Total">How many keys the whole database has.</param>
public sealed record KeysPage(string Cursor, long Total, IReadOnlyList<DataKey> Keys);

public sealed record KeyEntry(string Id, IReadOnlyList<IReadOnlyList<KeyValue>>? Fields = null);

/// <summary>What one key holds: <c>GET /services/{id}/database/key</c>.</summary>
/// <param name="Partial">There is more than came.</param>
public sealed record KeyDetail(string Type, long Ttl, long Size, long Memory, bool Partial = false, KeyValue? Value = null,
    IReadOnlyList<IReadOnlyList<KeyValue>>? Fields = null, IReadOnlyList<KeyValue>? Items = null, IReadOnlyList<KeyEntry>? Entries = null);

/// <summary>What of <c>GET /services/{id}</c> tells what a database speaks.</summary>
public sealed record DataService(DataEngine? Database = null);

/// <param name="PointInTimeRecovery">It can go back to any second.</param>
public sealed record DataEngine(string Engine, bool? PointInTimeRecovery = null)
{
    /// <summary>What a template's database speaks, so that its page need not wait to be told.</summary>
    public static string? Of(string? template)
    {
        foreach (var (start, engine) in new[] { ("postgres", "postgres"), ("mysql", "mysql"), ("mariadb", "mysql"), ("redis", "redis"), ("valkey", "redis"), ("mongo", "mongo") })
        {
            if (template?.StartsWith(start, StringComparison.OrdinalIgnoreCase) == true) return engine;
        }
        return null;
    }
}

/// <summary>What is asked of a table's rows.</summary>
/// <param name="Full">Its long values are not cut.</param>
/// <param name="Counts">How many there are is told too, which may take a while.</param>
public sealed record RowsAsked(string Table, long Offset, int Limit, DataSort? Sort = null, IReadOnlyList<DataFilter>? Filters = null, bool Full = false, bool Counts = true);

/// <summary>What a database holds. What it cannot answer it says as a <see cref="LogUnread"/>.</summary>
public interface IDataSource
{
    Task<IReadOnlyList<DataTable>> Tables(CancellationToken stop = default);
    Task<RowsPage> Rows(RowsAsked what, CancellationToken stop = default);
    Task<KeysPage> Keys(string pattern, string cursor, int limit, CancellationToken stop = default);

    /// <summary>Null once the key is gone.</summary>
    Task<KeyDetail?> Key(string hex, CancellationToken stop = default);
}

/// <summary>The database of a service.</summary>
public sealed class DataSource(HttpClient http, Guid service, Guid? environment) : IDataSource
{
    /// <summary>What it speaks: "postgres", "mysql", "redis", "mongo"; null for one that cannot be browsed.</summary>
    public async Task<string?> Engine(CancellationToken stop = default) =>
        (await LogSource.Get(http, $"services/{service}?{LogSource.Of([("environment", environment?.ToString())])}", answer => answer.Deserialize(Answers.Default.DataService) ?? throw new JsonException(), stop))?.Database?.Engine;

    public async Task<IReadOnlyList<DataTable>> Tables(CancellationToken stop = default) => (await Get("tables", Answers.Default.IReadOnlyListDataTable, stop))!;

    public async Task<RowsPage> Rows(RowsAsked what, CancellationToken stop = default) => (await Get("rows", Answers.Default.RowsPage, stop, false,
        ("table", what.Table), ("offset", $"{what.Offset}"), ("limit", $"{what.Limit}"), ("sort", what.Sort?.Column), ("desc", what.Sort?.Desc == true ? "true" : null),
        ("filters", what.Filters is { Count: > 0 } filters ? JsonSerializer.Serialize(filters, Answers.Default.IReadOnlyListDataFilter) : null), ("full", what.Full ? "true" : null), ("count", what.Counts ? null : "false")))!;

    public async Task<KeysPage> Keys(string pattern, string cursor, int limit, CancellationToken stop = default) =>
        (await Get("keys", Answers.Default.KeysPage, stop, false, ("pattern", pattern), ("cursor", cursor), ("limit", $"{limit}")))!;

    public Task<KeyDetail?> Key(string hex, CancellationToken stop = default) => Get("key", Answers.Default.KeyDetail, stop, true, ("key", hex));

    private async Task<T?> Get<T>(string what, JsonTypeInfo<T> type, CancellationToken stop, bool mayBeGone = false, params (string Name, string? Value)[] by) where T : class
    {
        try
        {
            return await LogSource.Get(http, $"services/{service}/database/{what}?{LogSource.Of([.. by, ("environment", environment?.ToString())])}",
                answer => answer.Deserialize(type) ?? throw new JsonException(), stop, mayBeGone);
        }
        catch (LogUnread e) when (e.Refused) { throw new LogUnread(Refusal(e.Message), refused: true); }
    }

    /// <summary>What a database says when it refuses, without what it says about a statement that nobody here wrote.</summary>
    public static string Refusal(string says)
    {
        var words = string.Join('\n', says.Split('\n').TakeWhile(line => !Aside.Any(one => line.StartsWith(one, StringComparison.Ordinal)))).Trim();
        return words == "" ? says : char.ToUpperInvariant(words[0]) + words[1..];
    }

    private static readonly string[] Aside = ["LINE ", "DETAIL:", "HINT:", "CONTEXT:", "WHERE:"];
}
