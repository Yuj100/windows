using System.Text.RegularExpressions;

namespace Servera.Core;

/// <summary>What a text of somebody's settings is written in.</summary>
public enum CodeLanguage { None, Value, Shell, Headers }

public static partial class Syntax
{
    /// <summary>What was typed into a setting, by its language.</summary>
    public static IReadOnlyList<CodePart> Of(CodeLanguage language, string text) => text.Length > Most ? [] : language switch
    {
        CodeLanguage.Value => Filled(text, Value(text)),
        CodeLanguage.Shell => Shell(text),
        CodeLanguage.Headers => Headers(text),
        _ => [],
    };

    /// <summary>A command as a shell reads it, as the dashboard does (<c>web/src/lib/syntax.ts</c>).</summary>
    private static List<CodePart> Shell(string text)
    {
        var all = new List<CodePart>();
        // Where a command begins: at the start, after an operator or a line's end, and after what stands before one.
        bool begins = true, apart = true;
        // sudo and the like, while the command after it has not come; and whether the next word belongs to an option of that.
        var (led, taken) = ("", false);
        foreach (Match match in ShellWord().Matches(text))
        {
            var word = match.Value;
            if (match.Groups[1].Success)
            {
                // A line that goes on with a \ is only space.
                if (GoesOn().Replace(word, "").Contains('\n')) (begins, led, taken) = (true, "", false);
                apart = true;
                continue;
            }
            var (free, next) = (apart && begins && !taken, taken);
            if (apart) taken = false;
            if (match.Groups[2].Success && apart) Add(0, word.Length, CodeKind.Comment);
            else if (match.Groups[3].Success) all.AddRange(Quoted(match, word));
            else if (match.Groups[4].Success)
            {
                Add(0, word.Length, CodeKind.Punct);
                (begins, led, taken, apart) = (!Redirects().IsMatch(word), "", false, true);
                continue;
            }
            else if (match.Groups[5].Success) all.AddRange(Variable(match.Index, word));
            else if (free && Sets().IsMatch(word))
            {
                Named(word.IndexOf('='));
                apart = false;
                continue; // the command comes after it
            }
            else if (free && word[0] != '-')
            {
                Add(0, word.Length, CodeKind.Key);
                begins = Before().IsMatch(word);
                (led, apart) = (begins ? word : "", false);
                continue;
            }
            else if (apart && Option().IsMatch(word))
            {
                Named(word.IndexOf('='));
                next |= free && led != "";
                taken = next && Takes(led, word);
            }
            else if (apart) Put(0, Value(word));
            // A word that goes on, as in a"b", changes nothing about what comes.
            if (apart) begins = next;
            apart = false;

            void Add(int from, int length, CodeKind kind) => all.Add(new(match.Index + from, length, kind));

            void Put(int from, IEnumerable<CodePart> parts) => all.AddRange(parts.Select(one => one with { Start = one.Start + match.Index + from }));

            // A name, and what it is set to after a =.
            void Named(int at)
            {
                Add(0, at < 0 ? word.Length : at, CodeKind.Literal);
                if (at < 0) return;
                Add(at, 1, CodeKind.Punct);
                Put(at + 1, Value(word[(at + 1)..]));
            }
        }
        return Painted(text.Length, all);

        // In double quotes the shell fills in what stands in ${…}.
        static IEnumerable<CodePart> Quoted(Match match, string word) =>
            word[0] == '"' ? Filled(word, [new(0, word.Length, CodeKind.String)]).Select(one => one with { Start = one.Start + match.Index }) : [new(match.Index, word.Length, CodeKind.String)];

        static bool Takes(string led, string option) => (led, option) switch
        {
            ("sudo", "-u" or "-g" or "-h" or "-p" or "-C" or "-D" or "-R" or "-T") or ("env", "-u" or "-C") or ("exec", "-a") or ("time", "-f" or "-o") => true,
            _ => false,
        };
    }

    /// <summary>The headers of a request, one on each line.</summary>
    private static List<CodePart> Headers(string text)
    {
        var all = new List<CodePart>();
        foreach (Match match in Header().Matches(text))
        {
            var (name, colon, value) = (match.Groups[1], match.Groups[2], match.Groups[3]);
            all.Add(new(name.Index, name.Length, CodeKind.Key));
            all.Add(new(colon.Index, colon.Length, CodeKind.Punct));
            all.AddRange(Filled(value.Value, Value(value.Value)).Select(one => one with { Start = one.Start + value.Index }));
        }
        return all;
    }

    /// <summary>A variable that is filled in stands out from whatever it is in.</summary>
    private static List<CodePart> Filled(string text, IEnumerable<CodePart> parts) => Painted(text.Length, parts.Concat(Variables().Matches(text).SelectMany(one => Variable(one.Index, one.Value))));

    /// <summary>Of <c>${{NAME}}</c>, which leads to a variable of Servera, the braces step back. Any other is the shell's own.</summary>
    private static CodePart[] Variable(int at, string name) => name.StartsWith("${{", StringComparison.Ordinal) && name.EndsWith("}}", StringComparison.Ordinal)
        ? [new(at, 3, CodeKind.Punct), new(at + 3, name.Length - 5, CodeKind.Number), new(at + name.Length - 2, 2, CodeKind.Punct)]
        : [new(at, name.Length, CodeKind.Variable)];

    /// <summary>A later part lies over an earlier one, and neighbours of one kind are one part.</summary>
    private static List<CodePart> Painted(int length, IEnumerable<CodePart> parts)
    {
        var kinds = new CodeKind?[length];
        foreach (var one in parts) Array.Fill(kinds, one.Kind, one.Start, one.Length);
        var all = new List<CodePart>();
        for (var at = 0; at < length;)
        {
            var from = at;
            while (++at < length && kinds[at] == kinds[from]) { }
            if (kinds[from] is { } kind) all.Add(new(from, at - from, kind));
        }
        return all;
    }

    [GeneratedRegex("""((?>(?:\s|\\\r?\n)+))|(#.*)|('[^']*'?|"(?>(?:[^"\\]|\\[\s\S])*)"?)|(\|\||&&|[|;&<>()]+)|(\$\{[^}]*\}?\}?|\$\w+|\$\([^)]*\)?)|((?>(?:[^\s'"|;&<>()$\\]|\\[\s\S]|\$(?![\w{(]))+))""")]
    private static partial Regex ShellWord();

    [GeneratedRegex(@"\\\r?\n")]
    private static partial Regex GoesOn();

    [GeneratedRegex(@"[<>]&?\z")]
    private static partial Regex Redirects();

    [GeneratedRegex(@"\A\w+=")]
    private static partial Regex Sets();

    [GeneratedRegex(@"\A(?:sudo|exec|env|export|time|nohup|then|do|else|if|while)\z")]
    private static partial Regex Before();

    [GeneratedRegex(@"\A--?[A-Za-z]")]
    private static partial Regex Option();

    [GeneratedRegex(@"^[ \t]*([^\s:]+)[ \t]*(:)[ \t]*([^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex Header();

    /// <summary><c>${NAME}</c>, and <c>${{NAME}}</c> as a setting leads to a variable.</summary>
    [GeneratedRegex(@"\$\{\{[^}]*\}\}|\$\{[^}]*\}?")]
    private static partial Regex Variables();
}
