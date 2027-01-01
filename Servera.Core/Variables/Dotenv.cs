using System.Text;

namespace Servera.Core.Variables;

/// <summary>Variables as the text of a .env file.</summary>
public static class Dotenv
{
    /// <summary>NAME=value lines by name, so that whoever reads them gets the same values back.</summary>
    public static string Write(IEnumerable<KeyValuePair<string, string>> values) => string.Join('\n', values.OrderBy(one => one.Key, StringComparer.Ordinal).Select(one => $"{one.Key}={Written(one.Value)}"));

    /// <summary>A value as it stands after NAME=, in quotes only where it would not be read back as it is.</summary>
    private static string Written(string value)
    {
        if (!value.Any(one => char.IsWhiteSpace(one) || "#\"'`\\".Contains(one))) return value;
        // JSON and the ways of Windows stay readable in single quotes.
        if (value.AsSpan().ContainsAny("\"\\") && !value.AsSpan().ContainsAny("'\n\r")) return $"'{value}'";
        var all = new StringBuilder("\"");
        foreach (var one in value) _ = one switch { '\\' => all.Append(@"\\"), '"' => all.Append("\\\""), '\n' => all.Append(@"\n"), '\r' => all.Append(@"\r"), _ => all.Append(one) };
        return all.Append('"').ToString();
    }
}
