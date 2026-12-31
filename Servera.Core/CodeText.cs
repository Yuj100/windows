using System.Text;

namespace Servera.Core;

/// <summary>A file as it is read: its lines, and the places a word is at.</summary>
public sealed class CodeText
{
    /// <summary>More places than this are not looked for.</summary>
    public const int Many = 5000;
    /// <summary>A line longer than this goes on in the next one: nothing draws half a megabyte in one.</summary>
    public const int Long = 10_000;
    /// <summary>What is longer than this is no word whose other places are shown.</summary>
    private const int Word = 60;
    /// <summary>Where each line begins.</summary>
    private readonly List<int> _lines = [0];
    /// <summary>Where a line was broken that is none in the file.</summary>
    private readonly List<int> _breaks = [];
    /// <summary>The lines that were broken, as they are written, and how many breaks there are up to their end.</summary>
    private readonly List<(int Start, int End, int Breaks)> _long = [];

    public CodeText(string text)
    {
        Text = Whole = text.ReplaceLineEndings("\n");
        if (Broken(Whole) is { } broken) Text = broken;
        for (var at = 0; (at = Text.IndexOf('\n', at)) >= 0;) _lines.Add(++at);
    }

    /// <summary>As it is written.</summary>
    public string Whole { get; }

    /// <summary>As it is shown, with the breaks in lines that are too long.</summary>
    public string Text { get; }

    public int Lines => _lines.Count;

    /// <summary>The line this letter is in, from 0.</summary>
    public int Line(int at) => _lines.BinarySearch(at) is >= 0 and var line ? line : ~_lines.BinarySearch(at) - 1;

    /// <summary>What a line is called: how many there are before it in the file. One that goes on has no number.</summary>
    public string Number(int line) => line > 0 && _breaks.BinarySearch(_lines[line] - 1) >= 0 ? "" : $"{line + 1 - Before(_lines[line])}";

    /// <summary>What was marked of the text, as it is written.</summary>
    public string Written(int from, int to) => Whole[(from - Before(from))..(to - Before(to))];

    /// <summary>What was read in the file as it is written, where it is shown. A line that was broken has no colours: thousands in one take long to draw.</summary>
    public IReadOnlyList<CodePart> Shown(IReadOnlyList<CodePart> parts)
    {
        if (_long.Count == 0) return parts;
        var (all, passed) = (new List<CodePart>(), 0);
        foreach (var part in parts)
        {
            while (passed < _long.Count && _long[passed].End <= part.Start) passed++;
            if (passed == _long.Count || part.End <= _long[passed].Start) all.Add(part with { Start = part.Start + (passed == 0 ? 0 : _long[passed - 1].Breaks) });
        }
        return all;
    }

    /// <summary>So many breaks stand before this letter.</summary>
    private int Before(int at) => _breaks.BinarySearch(at) is var one && one < 0 ? ~one : one;

    private string? Broken(string text)
    {
        StringBuilder? all = null;
        for (int at = 0, end; at < text.Length; at = end + 1)
        {
            end = text.IndexOf('\n', at) is >= 0 and var found ? found : text.Length;
            var start = at;
            while (end - at > Long)
            {
                all ??= new(text, 0, at, text.Length + 100);
                // A sign of two halves stays whole.
                var part = char.IsLowSurrogate(text[at + Long]) ? Long - 1 : Long;
                _breaks.Add(all.Append(text, at, part).Length);
                all.Append('\n');
                at += part;
            }
            if (at > start) _long.Add((start, end, _breaks.Count));
            all?.Append(text, at, Math.Min(end + 1, text.Length) - at);
        }
        return all?.ToString();
    }

    /// <summary>The letters of these lines, as far as there are any.</summary>
    public Range Of(int first, int last) => _lines[Math.Clamp(first, 0, Lines - 1)]..(last + 1 < Lines ? _lines[Math.Max(0, last + 1)] : Text.Length);

    /// <summary>Every place this is at.</summary>
    /// <param name="exact">Capitals are others than small letters.</param>
    public IReadOnlyList<int> Places(string word, Range within, bool exact = false)
    {
        var found = new List<int>();
        var (start, length) = within.GetOffsetAndLength(Text.Length);
        for (var at = start; word != "" && found.Count < Many && (at = Text.IndexOf(word, at, start + length - at, exact ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)) >= 0; at += word.Length) found.Add(at);
        return found;
    }

    /// <summary>What is marked is a word, and its other places are of interest.</summary>
    public static bool IsWord(string marked) => marked.Length is > 0 and <= Word && marked.All(one => char.IsLetterOrDigit(one) || one is '_' or '$');
}
