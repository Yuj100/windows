using System.Text.RegularExpressions;

namespace Servera.Core;

/// <summary>What a part of code is.</summary>
public enum CodeKind { Key, String, Number, Literal, Comment, Punct, Heading, Variable }

/// <summary>A stretch of a text that has a colour.</summary>
public readonly record struct CodePart(int Start, int Length, CodeKind Kind)
{
    public int End => Start + Length;
}

/// <summary>
/// Code told apart by its parts, so that it can be coloured. Nothing here is checked, and what no part names is only text. What a
/// program printed is read as the dashboard does (<c>web/src/lib/syntax.ts</c>), with the same tests: change both together. A
/// function's files are read as the Mac app does (<c>FunctionSyntax.swift</c>).
/// </summary>
public static partial class Syntax
{
    /// <summary>Longer than this it is shown as it is: nobody reads colours in it.</summary>
    public const int Most = 60_000;

    /// <summary>What a program or a server printed: JSON and XML in it are read, the rest is text.</summary>
    public static IReadOnlyList<CodePart> Output(string text)
    {
        if (text.Length > Most) return [];
        if (LooksXml().IsMatch(text)) return Read(text, 0, text.Length, Xml(), XmlKinds);
        var all = new List<CodePart>();
        for (var at = 0; at < text.Length;)
        {
            var end = text.IndexOf('\n', at) is >= 0 and var found ? found : text.Length;
            var line = text.AsSpan(at, end - at);
            // A line that is JSON, or a line of JSON spread over several. One that begins with [time] is neither.
            if (LooksJson().IsMatch(line) || JsonLine().IsMatch(line)) all.AddRange(Read(text, at, end, Json(), JsonKinds));
            at = end + 1;
        }
        return all;
    }

    /// <summary>One value: an address, a number, JSON or XML, or only text. Read as the Mac app does (<c>Syntax.swift</c>).</summary>
    public static IReadOnlyList<CodePart> Value(string text)
    {
        if (text.Length > Most) return [];
        if (LooksJson().IsMatch(text)) return Read(text, 0, text.Length, Json(), JsonKinds);
        if (LooksXml().IsMatch(text)) return Read(text, 0, text.Length, Xml(), XmlKinds);
        var inner = text.Trim();
        var start = text.IndexOf(inner, StringComparison.Ordinal);
        if (OnlyNumber().IsMatch(inner)) return [new(start, inner.Length, CodeKind.Number)];
        if (OnlyLiteral().IsMatch(inner)) return [new(start, inner.Length, CodeKind.Literal)];
        if (Address().Match(text, start, inner.Length) is not { Success: true } address) return [];
        var all = new List<CodePart>();
        Add(address.Groups[1], CodeKind.Key);
        Add(address.Groups[2], CodeKind.Punct);
        Add(address.Groups[3], CodeKind.Punct);
        Add(address.Groups[4], CodeKind.Number);
        if (address.Groups[5] is { Length: > 0 } query) all.AddRange(Read(text, query.Index, query.Index + query.Length, Query(), QueryKinds));
        Add(address.Groups[6], CodeKind.Comment);
        return all;

        void Add(Group part, CodeKind kind) { if (part.Length > 0) all.Add(new(part.Index, part.Length, kind)); }
    }

    /// <summary>
    /// A value that may go on in the next line between its parts, and within one only where that is longer than a line. Its colours
    /// go with it. It is never copied like this.
    /// </summary>
    public static (string Text, IReadOnlyList<CodePart> Parts) Breaking(string text, IReadOnlyList<CodePart> parts)
    {
        int[] breaks = text.Length > 1000 ? [] : [.. Ends().Matches(text).Select(one => one.Index + 1)];
        return (string.Concat(breaks.Prepend(0).Zip(breaks.Append(text.Length), (from, to) => text[from..to] + (to < text.Length ? "\u200B" : ""))),
            [.. parts.Select(one => one with { Start = one.Start + Before(one.Start), Length = one.Length + Before(one.End - 1) - Before(one.Start) })]);

        int Before(int at) => breaks.Count(one => one <= at);
    }

    private static readonly CodeKind[] QueryKinds = [CodeKind.Literal, CodeKind.Punct];
    private static readonly CodeKind[] JsonKinds = [CodeKind.Key, CodeKind.String, CodeKind.Number, CodeKind.Literal, CodeKind.Punct];
    private static readonly CodeKind[] XmlKinds = [CodeKind.Comment, CodeKind.Comment, CodeKind.Key, CodeKind.Literal, CodeKind.String];

    /// <summary>Reads by a pattern whose groups are kinds, in the order given. Neighbours of one kind are one part.</summary>
    private static List<CodePart> Read(string text, int from, int to, Regex pattern, CodeKind[] kinds)
    {
        var all = new List<CodePart>();
        // As if the stretch were alone.
        for (var match = pattern.Match(text, from, to - from); match.Success; match = match.NextMatch())
        {
            var kind = kinds[Which(match)];
            if (all is [.., var last] && last.Kind == kind && last.End == match.Index) all[^1] = last with { Length = last.Length + match.Length };
            else if (match.Length > 0) all.Add(new(match.Index, match.Length, kind));
        }
        return all;
    }

    /// <summary>The group a match was made by, from 0.</summary>
    private static int Which(Match match)
    {
        var group = 1;
        while (!match.Groups[group].Success) group++;
        return group - 1;
    }

    // What repeats never gives back, (?>…): a long text without an end to it would be read over and over.
    [GeneratedRegex("""("(?>(?:[^"\\\n]|\\.)*)"(?=\s*:))|("(?>(?:[^"\\\n]|\\.)*)"?)|(-?\b[0-9]+(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?\b)|\b(true|false|null)\b|([{}[\],:])""")]
    private static partial Regex Json();

    [GeneratedRegex("""\A(?>\s*)(?:\{(?>\s*)(?:"|\}|\z)|\[(?>\s*)(?:["{[\]]|-?[0-9]+(?:\.[0-9]+)?(?>\s*)[,\]]|(?:true|false|null)\b|\z))""")]
    private static partial Regex LooksJson();

    [GeneratedRegex("""\A(?>\s*)(?:"(?>(?:[^"\\]|\\.)*)"(?>\s*)(?::.*|,)?|[}\]],?)(?>\s*)\z""")]
    private static partial Regex JsonLine();

    [GeneratedRegex("""\A(?>\s*)<(?:[A-Za-z](?>[A-Za-z0-9_:.-]*)[\s/>]|[?!])""")]
    private static partial Regex LooksXml();

    [GeneratedRegex("""(<!--[\s\S]*?(?:-->|\z))|(<[?!][^>]*>?)|(</?[A-Za-z0-9_:.-]+|/?>)|((?<![A-Za-z0-9_:.-])(?>[A-Za-z0-9_:.-]+)(?==["']))|((?<==)(?:"[^"<>]*"|'[^'<>]*'))""")]
    private static partial Regex Xml();

    [GeneratedRegex(@"\A-?[0-9]+(?:\.[0-9]+)?\z")]
    private static partial Regex OnlyNumber();

    [GeneratedRegex(@"\A(?:true|false|null)\z", RegexOptions.IgnoreCase)]
    private static partial Regex OnlyLiteral();

    [GeneratedRegex(@"\A([a-z](?>[a-z0-9+.-]*))(://)[^/?#\s]*?(?:(:)([0-9]+))?(?:[/][^?#\s]*)?(\?[^#\s]*)?(#\S*)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    [GeneratedRegex(@"(?<=[?&])([^?&=]+)(?==)|([?&=])")]
    private static partial Regex Query();

    /// <summary>The end of a part: what separates it from the next.</summary>
    [GeneratedRegex(@"[/@:?&=,\-](?=[^/@:?&=,\-])")]
    private static partial Regex Ends();
}
