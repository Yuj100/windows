using System.Text.RegularExpressions;

namespace Servera.Core;

public static partial class Syntax
{
    /// <summary>A function's file, read by the language its name ends with; one that nobody knows here has no colours.</summary>
    public static IReadOnlyList<CodePart> File(string path, string text)
    {
        if (text.Length > Most) return [];
        return path[(path.LastIndexOf('.') + 1)..].ToLowerInvariant() switch
        {
            "ts" or "tsx" or "mts" or "cts" or "js" or "jsx" or "mjs" or "cjs" => Script.Read(text),
            "py" => Python.Read(text),
            "go" => Go.Read(text),
            "php" => Php.Read(text),
            "json" => JsonFile.Read(text),
            "yml" or "yaml" or "toml" => Config.Read(text),
            "md" or "markdown" => Markdown.Read(text),
            "css" => Css.Read(text),
            "html" or "htm" or "xml" or "svg" => Read(text, 0, text.Length, Xml(), XmlKinds),
            _ => [],
        };
    }

    private const string LineComment = "//[^\n]*", BlockComment = @"/\*[\s\S]*?(?:\*/|\z)", HashComment = "#[^\n]*";
    private const string Double = """
        "(?>(?:\\.|[^"\\\n])*)"?
        """, Single = @"'(?>(?:\\.|[^'\\\n])*)'?";
    private const string Number = @"\b(?:0[xX][0-9a-fA-F_]+|[0-9][0-9_]*(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?n?)\b";
    /// <summary>A keyword, a value, a type or a name: what it is, its letters say.</summary>
    private const string Word = "[A-Za-z_$][A-Za-z0-9_$]*";

    private static readonly Grammar Script = new(
        "import export from default const let var function return if else for while do switch case break continue new class extends async await try catch finally throw typeof instanceof in of type interface as enum "
        + "implements public private protected readonly static yield delete void this super satisfies declare namespace keyof",
        "true false null undefined NaN Infinity",
        (LineComment, CodeKind.Comment), (BlockComment, CodeKind.Comment), (@"`(?>(?:\\.|[^`\\])*)`?", CodeKind.String), (Double, CodeKind.String), (Single, CodeKind.String), (Number, CodeKind.Number), (Word, null));

    private static readonly Grammar Python = new(
        "def class return if elif else for while in not and or is import from as with try except finally raise lambda yield async await pass break continue global nonlocal del assert match case",
        "True False None",
        (HashComment, CodeKind.Comment), (""""(?:[rRbBfFuU]{0,2})(?:"""[\s\S]*?(?:"""|\z)|'''[\s\S]*?(?:'''|\z))"""", CodeKind.String),
        ($"[rRbBfFuU]{{0,2}}{Double}", CodeKind.String), ($"[rRbBfFuU]{{0,2}}{Single}", CodeKind.String), (Number, CodeKind.Number), (Word, null));

    private static readonly Grammar Go = new(
        "package import func return if else for range switch case default break continue go defer select chan map struct interface type var const fallthrough goto",
        "true false nil iota",
        (LineComment, CodeKind.Comment), (BlockComment, CodeKind.Comment), ("`[^`]*`?", CodeKind.String), (Double, CodeKind.String), (@"'(?:\\.|[^'\\\n])+'", CodeKind.String), (Number, CodeKind.Number), (Word, null));

    private static readonly Grammar Php = new(
        "function return if else elseif foreach for while as echo new class public private protected static use namespace require require_once include try catch throw fn match array isset unset extends implements",
        "true false null TRUE FALSE NULL",
        (LineComment, CodeKind.Comment), (BlockComment, CodeKind.Comment), (HashComment, CodeKind.Comment), (Double, CodeKind.String), (Single, CodeKind.String), (Number, CodeKind.Number), (Word, null));

    private static readonly Grammar JsonFile = new("", "true false null", ($@"{Double}(?<="")(?=\s*:)", CodeKind.Key), (Double, CodeKind.String), ($"-?{Number}", CodeKind.Number), (Word, null));

    private static readonly Grammar Config = new(
        "", "true false null yes no on off",
        (HashComment, CodeKind.Comment), (@"^(?>[ \t-]*)(?>[A-Za-z0-9_.""'-]+)(?=\s*[:=])", CodeKind.Key), (Double, CodeKind.String), (Single, CodeKind.String), (Number, CodeKind.Number), (Word, null));

    private static readonly Grammar Markdown = new("", "", ("^#{1,6}[^\n]*", CodeKind.Heading), ("`[^`\n]*`", CodeKind.String));

    private static readonly Grammar Css = new(
        "", "",
        (BlockComment, CodeKind.Comment), (Double, CodeKind.String), (Single, CodeKind.String), (@"#[0-9a-fA-F]{3,8}\b", CodeKind.Number), (Number, CodeKind.Number), (@"(?<![a-z-])(?>[a-z-]+)(?=\s*:)", CodeKind.Key));

    /// <summary>One language: patterns in the order they are tried, each for one kind.</summary>
    private sealed class Grammar(string keywords, string values, params (string Pattern, CodeKind? Kind)[] parts)
    {
        /// <summary>Made when a file of it is first shown.</summary>
        private readonly Lazy<Regex> _pattern = new(() => new(string.Join('|', parts.Select(one => $"({one.Pattern})")), RegexOptions.Multiline | RegexOptions.CultureInvariant));
        private readonly HashSet<string> _keywords = [.. keywords.Split(' ')], _values = [.. values.Split(' ')];

        public List<CodePart> Read(string text)
        {
            var all = new List<CodePart>();
            for (var match = _pattern.Value.Match(text); match.Success; match = match.NextMatch())
            {
                if ((parts[Which(match)].Kind ?? Named(match.Value, match.Index > 0 ? text[match.Index - 1] : ' ')) is { } kind && match.Length > 0) all.Add(new(match.Index, match.Length, kind));
            }
            return all;
        }

        /// <param name="before">What stands after a dot is a property, whatever its letters: process.env.DATABASE_URL.</param>
        private CodeKind? Named(string word, char before) =>
            _keywords.Contains(word) ? CodeKind.Key : _values.Contains(word) ? CodeKind.Number : before != '.' && char.IsAsciiLetterUpper(word[0]) ? CodeKind.Literal : null;
    }
}
