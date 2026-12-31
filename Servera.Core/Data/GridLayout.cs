namespace Servera.Core.Data;

/// <summary>A cell; with <c>To</c>, whole rows from its own to there.</summary>
public readonly record struct GridSpot(int Row, int Col, int? To = null)
{
    public int First => Math.Min(Row, To ?? Row);
    public int Last => Math.Max(Row, To ?? Row);
    public bool Whole => To != null;

    /// <summary>These rows are chosen as a whole.</summary>
    public bool Holds(int row) => Whole && row >= First && row <= Last;
}

/// <summary>What a point of a grid is on: a name, the end of a column, what opens a row, or a cell.</summary>
public enum GridPart { Nothing, Name, Edge, Opener, Cell }

public readonly record struct GridHit(GridPart Part, int Row = -1, int Col = -1);

/// <summary>Where every column stands, and which part of the rows is in view. The first column stays while the others pass under it.</summary>
/// <param name="Row">So high is each row.</param>
public sealed record GridLayout(IReadOnlyList<double> Widths, double Row = 36)
{
    /// <summary>What stands before the first column, and the room beside a value.</summary>
    public const double Gutter = 36, Pad = 12;
    public const double Narrowest = 72;
    /// <summary>Where a column stops by itself: a longer value is cut there, and read whole in its row.</summary>
    public const double Widest = 320;
    /// <summary>Somebody may drag it to this.</summary>
    public const double Least = 56, Most = 1200;
    /// <summary>The room after the last column.</summary>
    public const double After = 20;
    /// <summary>What Windows draws loses its place beyond some 16 million points: so many rows stay below it.</summary>
    public const int MostRows = 300_000;

    public IReadOnlyList<double> Lefts { get; } = Begin(Widths);
    /// <summary>Where the last column ends, and where the first does.</summary>
    public double Total { get; } = Gutter + Widths.Sum();
    public double Frozen { get; } = Gutter + Widths.FirstOrDefault();
    /// <summary>The names stand above the rows, so high.</summary>
    public double Head => Row + 4;

    private static double[] Begin(IReadOnlyList<double> widths)
    {
        var (lefts, at) = (new double[widths.Count], Gutter);
        for (var i = 0; i < lefts.Length; at += widths[i++]) lefts[i] = at;
        return lefts;
    }

    /// <summary>The width that shows a column's name, its type and its longest value whole.</summary>
    /// <param name="head">So wide are its name and type.</param>
    /// <param name="letter">So wide is one letter of a value.</param>
    public static double Natural(double head, int longest, double letter) => Math.Max(Narrowest, Math.Ceiling(Math.Max(head + 20, longest * letter) + 2 * Pad));

    /// <summary>
    /// Every column is as wide as it needs to be, up to a limit, and what is left of the window goes to the ones that were cut.
    /// </summary>
    public static IReadOnlyList<double> Fit(IReadOnlyList<double> natural, double room)
    {
        var widths = natural.Select(one => Math.Min(one, Widest)).ToArray();
        var left = room - widths.Sum();
        for (var cut = Cut(); cut.Length > 0 && left >= cut.Length; cut = Cut())
        {
            var share = Math.Floor(left / cut.Length);
            foreach (var i in cut)
            {
                var more = Math.Min(share, natural[i] - widths[i]);
                (widths[i], left) = (widths[i] + more, left - more);
            }
        }
        return widths;
        int[] Cut() => [.. Enumerable.Range(0, widths.Length).Where(i => natural[i] > widths[i])];
    }

    /// <summary>The layout for a window.</summary>
    /// <param name="own">What somebody made of a column, by its name.</param>
    /// <param name="wide">Where there is little room, the first column leaves some for the others.</param>
    public static GridLayout Of(IReadOnlyList<GridColumn> columns, IReadOnlyList<double> natural, IReadOnlyDictionary<string, double> own, double width, bool wide, double letter, double row = 36)
    {
        var set = columns.Select(one => own.TryGetValue(one.Name, out var given) ? given : (double?)null).ToArray();
        var free = Enumerable.Range(0, columns.Count).Where(i => set[i] == null).ToArray();
        var fitted = Fit([.. free.Select(i => i == 0 && !wide && columns.Count > 1 ? Math.Min(natural[0], Math.Max(148, letter * 16)) : natural[i])], width - Gutter - After - (set.Sum() ?? 0));
        for (var i = 0; i < free.Length; i++) set[free[i]] = fitted[i];
        return new([.. set.Select(one => one!.Value)], row);
    }

    /// <summary>The columns to be seen in a window that begins at <paramref name="x"/>, without the first.</summary>
    public IEnumerable<int> Seen(double x, double width)
    {
        for (var i = 1; i < Widths.Count; i++) if (Lefts[i] + Widths[i] > x + Frozen && Lefts[i] < x + width) yield return i;
    }

    /// <summary>Where a column begins in the window. The first one's begins with what is before it.</summary>
    public double Left(int col, double x) => col == 0 ? 0 : Lefts[col] - x;
    public double Right(int col, double x) => col == 0 ? Frozen : Lefts[col] + Widths[col] - x;

    public int? Column(double at, double x)
    {
        if (Widths.Count == 0) return null;
        if (at < Frozen) return 0;
        for (var i = 1; i < Widths.Count; i++) if (at + x >= Lefts[i] && at + x < Lefts[i] + Widths[i]) return i;
        return null;
    }

    /// <summary>What is under a point of the window.</summary>
    /// <param name="count">There are so many rows.</param>
    public GridHit Hit(double atX, double atY, double x, double y, int count)
    {
        if (atY < Head)
        {
            for (var i = Widths.Count - 1; i >= 0; i--)
            {
                if (Math.Abs(Right(i, x) - atX) <= 4 && (i == 0 || Right(i, x) > Frozen)) return new(GridPart.Edge, Col: i);
            }
            return Column(atX, x) is { } name ? new(GridPart.Name, Col: name) : default;
        }
        var row = (int)Math.Floor((atY - Head + y) / Row);
        if (row < 0 || row >= count || Widths.Count == 0) return default;
        // Beside the last column it is still that row.
        return atX < Gutter ? new(GridPart.Opener, row, 0) : new(GridPart.Cell, row, Column(atX, x) ?? Widths.Count - 1);
    }

    /// <summary>The rows in a window, the last one not among them.</summary>
    public (int From, int To) Rows(double y, double height, int count, int ahead = 0)
    {
        var from = Math.Clamp((int)Math.Floor(y / Row) - ahead, 0, count);
        return (from, Math.Clamp((int)Math.Ceiling((y + height - Head) / Row) + ahead, from, count));
    }

    /// <summary>Where the window goes to so that a cell is in it: no farther than it must.</summary>
    public (double X, double Y) Reveal(int row, int col, double x, double y, double width, double height)
    {
        double top = row * Row, room = Math.Max(Row, height - Head);
        if (top < y) y = top; else if (top + Row > y + room) y = top + Row - room;
        if (col == 0) return (0, y);
        double left = Lefts[col] - Frozen, right = Lefts[col] + Widths[col] + After;
        // One that is wider than the window begins in it.
        if (left < x) x = left; else if (right > x + width) x = Math.Min(right - width, left);
        return (Math.Max(0, x), y);
    }
}

/// <summary>Where a key leads.</summary>
public enum GridMove { Up, Down, Left, Right, Top, Bottom, Start, End, PageUp, PageDown }

public static class GridHand
{
    /// <summary>The cell a key leads to from another one.</summary>
    /// <param name="spot">Null while none is chosen: the first key chooses where the window stands.</param>
    /// <param name="further">Whole rows are chosen, from the first to there.</param>
    /// <param name="top">The first row in the window, which shows so many of them.</param>
    public static GridSpot Move(GridSpot? spot, GridMove move, bool further, int rows, int columns, int top, int screen)
    {
        var at = spot ?? new(Math.Clamp(top, 0, rows - 1), 0);
        int reach = at.To ?? at.Row;
        return move switch
        {
            GridMove.Down => Down(spot == null ? at.Row : reach + 1),
            GridMove.Up => Down(spot == null ? at.Row : reach - 1),
            GridMove.PageDown => Down(reach + screen),
            GridMove.PageUp => Down(reach - screen),
            GridMove.Top => Down(0),
            GridMove.Bottom => Down(rows - 1),
            GridMove.Right => Across(spot == null ? 0 : at.Col + 1),
            GridMove.Left => Across(at.Col - 1),
            GridMove.Start => Across(0),
            _ => Across(columns - 1),
        };

        GridSpot Down(int to)
        {
            to = Math.Clamp(to, 0, rows - 1);
            return further ? at with { To = to } : new(to, at.Col);
        }

        GridSpot Across(int to) => new(at.Row, Math.Clamp(to, 0, columns - 1));
    }
}
