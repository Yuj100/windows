using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Servera.Core.Data;

/// <summary>What stands in a cell: a value, or a word about one: NULL, or what bytes are. A field that is not there has neither.</summary>
public readonly record struct GridCell(string? Text, string? Word = null)
{
    public static readonly GridCell Null = new(null, "NULL");

    public static GridCell Of(string? value) => value == null ? Null : new(value);

    public bool IsNull => this == Null;
    public bool IsNone => Text == null && Word == null;
}

/// <summary>A column of a grid, whatever it is a grid of.</summary>
/// <param name="Longest">So many letters has its longest value in the first rows, for the width it opens with.</param>
public sealed record GridColumn(string Name, string? Type = null, DataKind Kind = DataKind.Other, int Longest = 4)
{
    /// <summary>Numbers stand at the end of their column.</summary>
    public bool End => Kind == DataKind.Number;
}

/// <param name="Cut">The columns whose value is longer than what is here.</param>
public sealed record GridRow(IReadOnlyList<GridCell> Cells, IReadOnlySet<int>? Cut = null)
{
    public bool IsCut(int col) => Cut?.Contains(col) == true;
}

/// <summary>What of a row is written, on its line and into other programs.</summary>
public static partial class GridText
{
    /// <summary>More than this never fits a cell.</summary>
    private const int Most = 200;

    /// <summary>A cell in one line, and whether that is a word about its value.</summary>
    public static (string Text, bool Word)? Line(GridRow row, int col, DataKind kind)
    {
        if (col >= row.Cells.Count) return null;
        var cell = row.Cells[col];
        if (cell.Text is not { } text) return cell.Word is { Length: > 0 } word ? (word, true) : null;
        if (text == "") return ("empty", true);
        if (kind == DataKind.Binary && DataBytes.Of(text, row.IsCut(col)) is { } bytes) return (bytes.Says, true);
        // Never half of a letter that is written as two.
        if (text.Length > Most) text = text[..(char.IsHighSurrogate(text[Most - 1]) ? Most - 1 : Most)];
        return (Breaks().Replace(text, " "), false);
    }

    /// <summary>The row read out: each name with its value.</summary>
    public static string Spoken(IReadOnlyList<GridColumn> columns, GridRow? row) =>
        row == null ? "Loading" : string.Join(", ", Enumerable.Range(0, Math.Min(columns.Count, 12)).Select(col => Line(row, col, columns[col].Kind) is var (text, _) ? $"{columns[col].Name}: {text}" : null).OfType<string>());

    /// <summary>Rows as a sheet takes them: tabs between the values, a line for each row, the names first.</summary>
    public static string Sheet(IReadOnlyList<GridColumn> columns, IEnumerable<GridRow> rows)
    {
        return string.Join('\n', rows.Select(row => row.Cells.Select(one => one.Text)).Prepend(columns.Select(one => (string?)one.Name)).Select(line => string.Join('\t', line.Select(Cell))));
        static string Cell(string? value) => value == null ? "" : value.AsSpan().ContainsAny("\t\n\r\"") ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }

    /// <summary>A row as JSON: numbers, booleans and JSON as themselves, digit for digit, the rest as text. What is not there is left out.</summary>
    public static string Json(IReadOnlyList<GridColumn> columns, GridRow row)
    {
        var fields = new List<string>();
        for (var i = 0; i < Math.Min(columns.Count, row.Cells.Count); i++)
        {
            var cell = row.Cells[i];
            if (cell.Text == null && !cell.IsNull) continue;
            fields.Add($"  {JsonText.Quote(columns[i].Name)}: {Value(cell.Text, columns[i].Kind)}");
        }
        return fields.Count == 0 ? "{}" : $"{{\n{string.Join(",\n", fields)}\n}}";

        static string Value(string? text, DataKind kind) => text == null ? "null"
            : kind is DataKind.Number or DataKind.Boolean or DataKind.Json && JsonText.Parse(text, any: true) is { } json ? JsonText.Pretty(json, 1) : JsonText.Quote(text);
    }

    [GeneratedRegex(@"\s*[\r\n]\s*|\t")]
    private static partial Regex Breaks();
}

/// <summary>Text that is JSON, without a value in it changing: 1.0 stays 1.0.</summary>
public static partial class JsonText
{
    /// <param name="any">A number or a word is one too, not only an object or a list.</param>
    public static JsonElement? Parse(string text, bool any = false)
    {
        var bare = text.AsSpan().Trim();
        if (!any && bare is not (['{', .., '}'] or ['[', .., ']'])) return null;
        try
        {
            using var read = JsonDocument.Parse(text);
            return read.RootElement.Clone();
        }
        catch (JsonException) { return null; }
    }

    /// <summary>One value in a line of its own.</summary>
    /// <param name="depth">So far in it stands.</param>
    public static string Pretty(JsonElement value, int depth = 0)
    {
        var text = new StringBuilder();
        Write(text, value, depth);
        return text.ToString();
    }

    private static void Write(StringBuilder text, JsonElement value, int depth)
    {
        var list = value.ValueKind == JsonValueKind.Array;
        if (!list && value.ValueKind != JsonValueKind.Object) { text.Append(Plain(value)); return; }
        text.Append(list ? '[' : '{');
        var some = false;
        void Next()
        {
            if (some) text.Append(',');
            some = true;
            text.Append('\n').Append(' ', 2 * (depth + 1));
        }
        if (list) foreach (var one in value.EnumerateArray()) { Next(); Write(text, one, depth + 1); }
        else foreach (var one in value.EnumerateObject()) { Next(); text.Append(Quote(Name(one))).Append(": "); Write(text, one.Value, depth + 1); }
        if (some) text.Append('\n').Append(' ', 2 * depth);
        text.Append(list ? ']' : '}');
    }

    /// <summary>A value that holds no others, as it is written.</summary>
    public static string Plain(JsonElement value) => value.ValueKind == JsonValueKind.String && Text(value) is { } text ? Quote(text) : value.GetRawText();

    /// <summary>What a text says; null for one with half a letter in it, which no text can hold.</summary>
    public static string? Text(JsonElement value)
    {
        try { return value.GetString(); }
        catch (InvalidOperationException) { return null; }
    }

    public static string Name(JsonProperty field)
    {
        try { return field.Name; }
        catch (InvalidOperationException) { return "\uFFFD"; }
    }

    /// <summary>What an object or a list holds, one after the other; null for a value that holds nothing.</summary>
    public static IReadOnlyList<(string Name, JsonElement Value)>? Parts(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => [.. value.EnumerateArray().Select((one, i) => ($"{i}", one))],
        JsonValueKind.Object => [.. value.EnumerateObject().Select(one => (Name(one), one.Value))],
        _ => null,
    };

    /// <summary>A short list of plain values reads best in one line: [ "admin", "billing" ].</summary>
    public static bool IsShort(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array && value.GetArrayLength() is > 0 and < 32 && value.EnumerateArray().All(one => one.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
        && value.EnumerateArray().Sum(one => Plain(one).Length + 2) <= 64;

    /// <summary>A name as people write it: in quotes only where it has to be.</summary>
    public static string Bare(string name) => Word().IsMatch(name) ? name : Quote(name);

    [GeneratedRegex(@"^[A-Za-z_$][\w$]*$")]
    private static partial Regex Word();

    /// <summary>In quotes, with only what must be written otherwise written so.</summary>
    public static string Quote(string text)
    {
        var all = new StringBuilder(text.Length + 2).Append('"');
        foreach (var one in text)
        {
            _ = one switch
            {
                '"' => all.Append("\\\""),
                '\\' => all.Append("\\\\"),
                '\n' => all.Append("\\n"),
                '\r' => all.Append("\\r"),
                '\t' => all.Append("\\t"),
                < ' ' => all.Append($"\\u{(int)one:x4}"),
                _ => all.Append(one),
            };
        }
        return all.Append('"').ToString();
    }
}
