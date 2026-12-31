using System.Text.RegularExpressions;

namespace Servera.Core.Data;

/// <summary>What a column holds.</summary>
public enum DataKind { Other, Number, Boolean, Time, Json, Binary, Choice, Text }

/// <summary>
/// The types of PostgreSQL, MySQL and MariaDB, read as the dashboard does (<c>web/src/features/database/columns.ts</c>), with the
/// same tests: change both together.
/// </summary>
public static partial class DataTypes
{
    public static DataKind Kind(string? type) => type switch
    {
        null => DataKind.Other,
        _ when type.EndsWith("[]", StringComparison.Ordinal) => DataKind.Other,
        _ when Number().IsMatch(type) => DataKind.Number,
        _ when type.StartsWith("bool", StringComparison.Ordinal) => DataKind.Boolean,
        _ when Time().IsMatch(type) => DataKind.Time,
        _ when Json().IsMatch(type) => DataKind.Json,
        _ when Binary().IsMatch(type) => DataKind.Binary,
        _ when type.StartsWith("enum(", StringComparison.Ordinal) => DataKind.Choice,
        _ when Text().IsMatch(type) => DataKind.Text,
        _ => DataKind.Other,
    };

    /// <summary>A type in as many letters as it needs: "timestamp with time zone" is timestamptz.</summary>
    public static string Short(string type)
    {
        foreach (var (pattern, word) in Shorter) type = pattern.Replace(type, word);
        return type;
    }

    /// <summary>The values there are to choose from: true and false, or those MySQL writes into the type, enum('open','paid').</summary>
    public static IReadOnlyList<string>? Choices(string? type) => Kind(type) switch
    {
        DataKind.Boolean => ["true", "false"],
        DataKind.Choice => [.. Choice().Matches(type!).Select(one => one.Groups[1].Value.Replace("''", "'"))],
        _ => null,
    };

    private static readonly (Regex, string)[] Shorter =
    [
        (new("^character varying"), "varchar"),
        (new(@"^character(?=\(|$|\[)"), "char"),
        (new(@"^timestamp(\(\d\))? with time zone"), "timestamptz"),
        (new(@"^timestamp(\(\d\))? without time zone"), "timestamp"),
        (new(@"^time(\(\d\))? with time zone"), "timetz"),
        (new(@"^time(\(\d\))? without time zone"), "time"),
        (new("^double precision"), "double"),
        (new("^bit varying"), "varbit"),
        (new(@"^(enum|set)\(.*\)$"), "$1"),
        // The schema a type is in says little, and its quotes nothing.
        (new("""^(?:"[^"]*"|\w+)\.(?=["\w])"""), ""),
        (new("""^"(.*)"(\[\])?$"""), "$1$2"),
    ];

    [GeneratedRegex(@"^(smallint|integer|bigint|numeric|real|double|decimal|money|int|tinyint|mediumint|float|oid)\b")]
    private static partial Regex Number();
    [GeneratedRegex(@"^(timestamp|date|time|datetime|year)\b")]
    private static partial Regex Time();
    [GeneratedRegex(@"^jsonb?\b")]
    private static partial Regex Json();
    [GeneratedRegex(@"^(bytea|blob|tinyblob|mediumblob|longblob|binary|varbinary)\b")]
    private static partial Regex Binary();
    [GeneratedRegex(@"^(text|character|varchar|char|bpchar|name|citext|tinytext|mediumtext|longtext)\b")]
    private static partial Regex Text();
    [GeneratedRegex("'((?:[^']|'')*)'")]
    private static partial Regex Choice();
}

/// <summary>What bytes are, from the hex a database writes them in.</summary>
/// <param name="Says">"PNG image · 24 KB", or "Binary · 1.2 MB".</param>
/// <param name="Ending">How the name of a file of it ends.</param>
/// <param name="Picture">It can be shown.</param>
public sealed record DataBytes(string Says, string Ending, bool Picture)
{
    /// <summary>Up to so many it is an id or a hash, which people read as hex.</summary>
    private const int Short = 32;

    private static readonly (string Hex, string Name, string Ending, bool Picture)[] Marks =
    [
        ("89504e470d0a1a0a", "PNG image", "png", true),
        ("ffd8ff", "JPEG image", "jpg", true),
        ("47494638", "GIF image", "gif", true),
        ("25504446", "PDF", "pdf", false),
        ("504b0304", "ZIP archive", "zip", false),
        ("1f8b", "gzip archive", "gz", false),
        ("4f676753", "Ogg audio", "ogg", false),
        ("494433", "MP3 audio", "mp3", false),
        ("53514c69746520666f726d6174", "SQLite database", "sqlite", false),
        ("", "Binary", "bin", false),
    ];

    /// <summary>Null for what is short enough to be read, and for what is no hex.</summary>
    /// <param name="cut">Only its beginning is here, and it has no size to tell.</param>
    public static DataBytes? Of(string value, bool cut = false)
    {
        if (!Hex(value)) return null;
        var size = (value.Length - 2) / 2;
        if (!cut && size <= Short) return null;
        var start = value[2..Math.Min(value.Length, 34)].ToLowerInvariant();
        var (_, name, ending, picture) = start.StartsWith("52494646", StringComparison.Ordinal) && start[16..].StartsWith("57454250", StringComparison.Ordinal)
            ? ("", "WebP image", "webp", true)
            : Marks.First(one => start.StartsWith(one.Hex, StringComparison.Ordinal));
        return new(cut ? name : $"{name} · {Format.Bytes(size)}", ending, picture);
    }

    /// <summary>The bytes themselves, for a picture or a file.</summary>
    public static byte[] Read(string value) => Hex(value) ? Convert.FromHexString(value.AsSpan(2, (value.Length - 2) / 2 * 2)) : [];

    private static bool Hex(string value) =>
        (value.StartsWith("\\x", StringComparison.Ordinal) || value.StartsWith("0x", StringComparison.Ordinal)) && !value.AsSpan(2).ContainsAnyExcept("0123456789abcdefABCDEF");
}
