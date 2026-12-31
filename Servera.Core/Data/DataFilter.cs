using System.Text.Json.Serialization;

namespace Servera.Core.Data;

public sealed record DataSort(string Column, bool Desc = false);

/// <summary>
/// A condition on a column, as the server reads it. What can be asked is the same as in the dashboard
/// (<c>web/src/features/database/filters.ts</c>).
/// </summary>
/// <param name="Op">"eq", "neq", "contains", "gt", "lt", "null" or "notnull".</param>
public sealed record DataFilter([property: JsonPropertyName("c")] string Column, string Op, [property: JsonPropertyName("v"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Value = null)
{
    /// <summary>What can be asked of a column, the likeliest first.</summary>
    public static IReadOnlyList<string> Conditions(DataKind kind) => kind switch
    {
        DataKind.Binary => ["null", "notnull"],
        DataKind.Number => ["eq", "gt", "lt", "neq", "contains", "null", "notnull"],
        DataKind.Time => ["gt", "lt", "contains", "eq", "neq", "null", "notnull"],
        DataKind.Boolean or DataKind.Choice => ["eq", "neq", "null", "notnull"],
        DataKind.Other => ["eq", "contains", "neq", "gt", "lt", "null", "notnull"],
        _ => ["contains", "eq", "neq", "gt", "lt", "null", "notnull"],
    };

    public static string Word(string op, DataKind kind) => op switch
    {
        "eq" => "is",
        "neq" => "is not",
        "contains" => "contains",
        "gt" => kind == DataKind.Time ? "is after" : "is more than",
        "lt" => kind == DataKind.Time ? "is before" : "is less than",
        "null" => "is NULL",
        _ => "is not NULL",
    };

    public static bool Needs(string op) => op is not ("null" or "notnull");

    /// <summary>For the rows that hold the same.</summary>
    public static DataFilter Same(string column, string? value) => new(column, value == null ? "null" : "eq", value);

    /// <summary>"status is paid".</summary>
    public string Says(DataKind kind) => Needs(Op) ? $"{Column} {Word(Op, kind)} {(Value is null or "" ? "empty" : Value)}" : $"{Column} {Word(Op, kind)}";
}

public static class DataFilters
{
    /// <summary>Another condition of the same kind on the same column takes the first one's place.</summary>
    /// <param name="instead">The one that is changed, whatever the new one asks.</param>
    public static IReadOnlyList<DataFilter> With(this IReadOnlyList<DataFilter> all, DataFilter next, DataFilter? instead = null)
    {
        var at = all.ToList().FindIndex(one => instead != null ? one == instead : one.Column == next.Column && one.Op == next.Op);
        return at < 0 ? [.. all, next] : [.. all.Take(at), next, .. all.Skip(at + 1).Where(one => one != next)];
    }
}
