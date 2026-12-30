namespace Servera.Core.Log;

/// <summary>A place in a log: before a letter of a line.</summary>
/// <param name="Line">The line's own number.</param>
public readonly record struct LogSpot(long Line, int At);

/// <summary>A line where it stands.</summary>
/// <param name="Rows">The parts of its text, a row each.</param>
/// <param name="Even">Its letters are all of one width.</param>
/// <param name="SameTime">It was written in the same second as the line before it, which says it.</param>
public sealed record LogItem(LogLine Line, IReadOnlyList<Range> Rows, bool Even, bool SameTime, double Y, double Height)
{
    public double Bottom => Y + Height;
}

/// <summary>
/// Where every line of a log stands: which rows its text takes and how high it is. The letters are all of one width, so thousands
/// of lines are measured by counting, and the place of each is known exactly before it is drawn.
/// </summary>
/// <param name="uneven">The rows of a text with letters of another width, in the room a row has.</param>
public sealed class LogLayout(Func<string, double, IReadOnlyList<Range>> uneven)
{
    /// <summary>A second that goes on for longer is said again every so many lines, so that the time is always in sight.</summary>
    private const int Again = 8;
    /// <summary>Between the time and the text, above the first line, and around each.</summary>
    private const double Gap = 16, Top = 8, Above = 2, Below = 2;
    /// <summary>How many lines it remembers the rows of, those that are not shown any more among them.</summary>
    private const int Known = 30_000;

    private readonly Dictionary<long, (IReadOnlyList<Range> Rows, bool Even)> _shapes = [];
    private readonly Dictionary<long, int> _places = [];
    private readonly List<LogItem> _items = [];

    public IReadOnlyList<LogItem> Items => _items;
    public double Height { get; private set; }

    /// <summary>Room at both sides.</summary>
    public double Inset { get; private set; }
    /// <summary>How wide a letter is, and how high a row.</summary>
    public double Letter { get; private set; }
    public double Row { get; private set; }
    /// <summary>Where the texts begin, after the time.</summary>
    public double TextX => Inset + 8 * Letter + Gap;
    /// <summary>How many letters a row has room for.</summary>
    private int _letters;

    /// <summary>Puts the lines in their places. What was measured before is kept as long as a row has the same room.</summary>
    public void Lay(IReadOnlyList<LogLine> lines, double width, double inset, double letter, double row)
    {
        (Inset, Row) = (inset, row);
        var letters = Math.Max(8, (int)((width - inset - (inset + 8 * letter + Gap)) / letter));
        if (letters != _letters || letter != Letter || _shapes.Count > Known) _shapes.Clear();
        (Letter, _letters) = (letter, letters);
        _items.Clear();
        _places.Clear();
        var y = Top;
        var ago = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (!_shapes.TryGetValue(line.Id, out var shape)) _shapes[line.Id] = shape = IsEven(line.Text) ? (Wrapped(line.Text, letters), true) : (uneven(line.Text, letters * letter), false);
            ago = i > 0 && line.At.ToUnixTimeSeconds() == lines[i - 1].At.ToUnixTimeSeconds() && ago + 1 < Again ? ago + 1 : 0;
            var height = Above + Math.Max(1, shape.Rows.Count) * row + Below;
            _places[line.Id] = i;
            _items.Add(new(line, shape.Rows, shape.Even, ago > 0, y, height));
            y += height;
        }
        Height = y;
    }

    /// <summary>Which of the lines in view it is, by its own number; null for one that is not here.</summary>
    public int? Place(long line) => _places.TryGetValue(line, out var place) ? place : null;

    /// <summary>The line at a height; the closest one above the first or below the last. Null where there is none.</summary>
    public int? At(double y)
    {
        if (_items.Count == 0) return null;
        int low = 0, high = _items.Count - 1;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_items[middle].Bottom <= y) low = middle + 1; else high = middle;
        }
        return low;
    }

    /// <summary>Where the rows of a line begin.</summary>
    public static double RowsY(LogItem item) => item.Y + Above;

    /// <summary>The spot that is meant by a point: the closest one, also from beside the text.</summary>
    /// <param name="within">Where in a row whose letters have other widths the point is.</param>
    public LogSpot? Spot(double x, double y, Func<LogItem, Range, double, int> within)
    {
        if (At(y) is not { } place) return null;
        var item = _items[place];
        if (y < item.Y) return new(item.Line.Id, 0);
        if (y >= item.Bottom) return new(item.Line.Id, item.Line.Text.Length);
        if (item.Rows.Count == 0) return new(item.Line.Id, 0);
        var row = item.Rows[Math.Clamp((int)((y - RowsY(item)) / Row), 0, item.Rows.Count - 1)];
        int from = row.Start.Value, length = row.End.Value - from;
        var at = item.Even ? (int)Math.Round((x - TextX) / Letter, MidpointRounding.AwayFromZero) : x <= TextX ? 0 : within(item, row, x - TextX);
        return new(item.Line.Id, from + Math.Clamp(at, 0, length));
    }

    /// <summary>Both ends of what is marked in the order they are read, by the places of their lines; null when a line is gone or nothing lies between.</summary>
    public ((int Place, int At) From, (int Place, int At) To)? Marked(LogSpot one, LogSpot other)
    {
        if (Place(one.Line) is not { } a || Place(other.Line) is not { } b || one == other) return null;
        return (a, one.At).CompareTo((b, other.At)) < 0 ? ((a, one.At), (b, other.At)) : ((b, other.At), (a, one.At));
    }

    /// <summary>The marked part of one line.</summary>
    public static Range? Marked(((int Place, int At) From, (int Place, int At) To)? marked, int place, int length)
    {
        if (marked is not { } all || place < all.From.Place || place > all.To.Place) return null;
        return (place == all.From.Place ? all.From.At : 0)..(place == all.To.Place ? all.To.At : length);
    }

    /// <summary>What is marked, as it is copied.</summary>
    public string Text(((int Place, int At) From, (int Place, int At) To) marked) => string.Join("\r\n", Enumerable.Range(marked.From.Place, marked.To.Place - marked.From.Place + 1)
        .Select(place => _items[place].Line.Text[Marked(marked, place, _items[place].Line.Text.Length)!.Value]));

    /// <summary>The rows of a line that are in sight between two heights. A line can have thousands of them.</summary>
    public Range InSight(LogItem item, double top, double bottom)
    {
        var first = Math.Clamp((int)Math.Floor((top - RowsY(item)) / Row), 0, item.Rows.Count);
        return first..Math.Clamp((int)Math.Ceiling((bottom - RowsY(item)) / Row), first, item.Rows.Count);
    }

    /// <summary>Every place of a word in a part of a text, and in what reaches into it, whatever its capitals.</summary>
    public static IEnumerable<Range> Hits(string text, string word, Range? part = null)
    {
        if (word == "") yield break;
        var (from, length) = (part ?? Range.All).GetOffsetAndLength(text.Length);
        var end = Math.Min(text.Length, from + length + word.Length - 1);
        for (var at = Math.Max(0, from - word.Length + 1); at < end && (at = text.IndexOf(word, at, end - at, StringComparison.OrdinalIgnoreCase)) >= 0; at += word.Length) yield return at..(at + word.Length);
    }

    /// <summary>
    /// Whether the letters of a text all have the width of the font's: those of Europe's languages, and the signs programs draw
    /// tables and progress with.
    /// </summary>
    private static bool IsEven(string text)
    {
        foreach (var c in text)
        {
            if (c is not (>= ' ' and <= '~' or >= '\u00A0' and < '\u0300' and not '\u00AD' or >= '\u0390' and < '\u0483' or >= '\u2010' and <= '\u2026' or >= '\u2500' and <= '\u259F')) return false;
        }
        return true;
    }

    /// <summary>Rows of letters that are all one wide: broken at a space, or anywhere in a word that is longer than a row.</summary>
    private static List<Range> Wrapped(string text, int letters)
    {
        var rows = new List<Range>();
        for (var from = 0; ;)
        {
            if (text.Length - from <= letters)
            {
                rows.Add(from..text.Length);
                return rows;
            }
            int end = from + letters, next = end;
            // The last space that still fits. What stands before it is more than what sets the line in, and the word after it
            // is one that has room in a row.
            var space = text.LastIndexOf(' ', end, letters + 1);
            if (space > from && text.AsSpan(from, space - from).ContainsAnyExcept(' '))
            {
                var after = text.AsSpan(space + 1).IndexOf(' ');
                if ((after < 0 ? text.Length - space - 1 : after) <= letters)
                {
                    end = space;
                    next = space + 1;
                    while (next < text.Length && text[next] == ' ') next++;
                }
            }
            rows.Add(from..end);
            if (next >= text.Length) return rows;
            from = next;
        }
    }
}
