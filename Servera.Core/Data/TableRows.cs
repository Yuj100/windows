using Servera.Core.Log;

namespace Servera.Core.Data;

/// <summary>
/// The rows of a table as someone scrolls through them. Only those around what is seen are read, in the order and with the
/// conditions they asked for.
/// </summary>
public sealed class TableRows(IDataSource source, DataTable table, TimeProvider? clock = null)
{
    /// <summary>So many are read at once, and so many of these pages are kept: those near the one that was read last.</summary>
    public const int Page = 100, Keeps = 60, Near = 20;
    /// <summary>Scrolling rests for this long before what it came to is asked for.</summary>
    private static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(90);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<int, (RowsPage Page, ILookup<int, int> Cut)> _pages = [];
    private readonly HashSet<int> _asking = [];
    private CancellationTokenSource _question = new(), _rest = new();
    private int? _end;
    private bool _unknown;

    public event Action? Changed;

    public DataTable Table => table;
    public DataSort? Sort { get; private set; }
    public IReadOnlyList<DataFilter> Filters { get; private set; } = [];
    /// <summary>Null until the first answer.</summary>
    public IReadOnlyList<DataColumn>? Columns { get; private set; }
    /// <summary>The same as a grid shows them, with the widths of the first rows there were.</summary>
    public IReadOnlyList<GridColumn> Look { get; private set; } = [];
    /// <summary>Why the last question has no answer.</summary>
    public string? Failure { get; private set; }
    /// <summary>The rows here are from before another order or another condition.</summary>
    public bool Waiting { get; private set; }
    public bool Busy { get; private set; }
    /// <summary>How many rows can be scrolled through, and whether there are just as many.</summary>
    public int Count { get; private set; }
    public bool Sure { get; private set; } = true;

    /// <summary>"1,234 rows", "about 1.2M rows", "more than 200 rows".</summary>
    public string? Words => Columns == null || Count == 0 ? null
        : $"{(Sure ? "" : _unknown ? "more than " : "about ")}{(Sure || Count < 100_000 ? Format.Count(Count) : Format.Short(Count))} row{(Count == 1 ? "" : "s")}";

    public Task Order(DataSort? sort) => Ask(sort, Filters);
    public Task Filter(IReadOnlyList<DataFilter> filters) => Ask(Sort, filters);

    /// <summary>The rows from before are shown until those that were asked for are here.</summary>
    private Task Ask(DataSort? sort, IReadOnlyList<DataFilter> filters)
    {
        (Sort, Filters, Waiting) = (sort, filters, true);
        return Reload();
    }

    public async Task Reload()
    {
        Stop();
        var mine = _question = new();
        Busy = true;
        Changed?.Invoke();
        try
        {
            var first = await Read(0, mine.Token);
            if (mine.IsCancellationRequested) return;
            _pages.Clear();
            Keep(0, first);
            _end = null;
            if (Columns == null || !Columns.SequenceEqual(first.Columns)) (Columns, Look) = (first.Columns, Looks(first));
            Failure = null;
            Measure();
        }
        catch (OperationCanceledException) { return; }
        catch (LogUnread e)
        {
            if (mine.IsCancellationRequested) return;
            Failure = e.Message;
        }
        (Waiting, Busy) = (false, false);
        Changed?.Invoke();
    }

    /// <summary>Nobody waits for what was asked any more.</summary>
    public void Stop()
    {
        _question.Cancel();
        _rest.Cancel();
        _asking.Clear();
        Busy = false;
    }

    /// <summary>These rows are in view, the last one not among them.</summary>
    public void Show(int from, int to)
    {
        if (Waiting || Failure != null || !_pages.TryGetValue(0, out var first) || first.Page.Rows.Count < Page || to <= from) return;
        _rest.Cancel();
        var wanted = Enumerable.Range(Math.Max(1, from / Page), Math.Max(0, (to - 1) / Page - Math.Max(1, from / Page) + 1)).Where(n => !_pages.ContainsKey(n) && !_asking.Contains(n) && n * Page < Count).ToArray();
        if (wanted.Length > 0) _ = Soon(wanted, _rest = new(), _question);
    }

    private async Task Soon(int[] wanted, CancellationTokenSource rest, CancellationTokenSource question)
    {
        try { await Task.Delay(Rest, _clock, rest.Token); }
        catch (OperationCanceledException) { return; }
        if (question.IsCancellationRequested) return;
        foreach (var n in wanted) _ = More(n, question);
    }

    private async Task More(int n, CancellationTokenSource question)
    {
        if (!_asking.Add(n)) return;
        RowsPage page;
        try { page = await Read(n, question.Token); }
        // It is asked for again when someone comes by.
        catch (LogUnread) { if (!question.IsCancellationRequested) _asking.Remove(n); return; }
        catch (OperationCanceledException) { return; }
        if (question.IsCancellationRequested) return;
        _asking.Remove(n);
        Keep(n, page);
        if (_pages.Count > Keeps) foreach (var far in _pages.Keys.Where(one => one != 0 && Math.Abs(one - n) > Near).ToArray()) _pages.Remove(far);
        Measure();
        Changed?.Invoke();
    }

    private void Keep(int n, RowsPage page) => _pages[n] = (page, (page.Cut ?? []).Where(one => one.Count == 2).ToLookup(one => one[0], one => one[1]));

    private async Task<RowsPage> Read(int n, CancellationToken stop) =>
        Plain(await source.Rows(new(table.Id, (long)n * Page, Page, Sort, Filters, Counts: n == 0), stop));

    /// <summary>PostgreSQL writes t and f, and reads true and false too.</summary>
    private static RowsPage Plain(RowsPage page)
    {
        var at = Enumerable.Range(0, page.Columns.Count).Where(i => DataTypes.Kind(page.Columns[i].Type) == DataKind.Boolean).ToHashSet();
        return at.Count == 0 ? page : page with { Rows = [.. page.Rows.Select(row => row.Select((one, i) => at.Contains(i) ? one switch { "t" => "true", "f" => "false", _ => one } : one).ToArray())] };
    }

    private static GridColumn[] Looks(RowsPage first) => [.. first.Columns.Select((one, i) =>
    {
        var kind = DataTypes.Kind(one.Type);
        // Bytes are told in words.
        return new GridColumn(one.Name, one.Type == null ? null : DataTypes.Short(one.Type), kind, kind == DataKind.Binary ? 22 : first.Rows.Select(row => row.ElementAtOrDefault(i)?.Length ?? 4).Append(4).Max());
    })];

    /// <summary>
    /// A count that took too long is an estimate for the whole table: near enough to scroll by, unless a condition leaves only a
    /// part of it. Then the end moves on for as long as rows come, until a page is not full.
    /// </summary>
    private void Measure()
    {
        var reached = 0;
        foreach (var (n, (page, _)) in _pages)
        {
            if (page.Rows.Count >= Page) reached = Math.Max(reached, (n + 1) * Page);
            else if (page.Rows.Count > 0 || n == 0) _end = Math.Min(_end ?? int.MaxValue, n * Page + page.Rows.Count);
        }
        var first = _pages[0].Page;
        var total = (int)Math.Min(first.Total, int.MaxValue);
        if (first.Exact) { (Count, Sure) = (total, true); return; }
        if (_end is { } end) { (Count, Sure) = (end, true); return; }
        _unknown = Filters.Count > 0 || total < 0;
        (Count, Sure) = (_unknown ? reached + Page : Math.Max(total, reached + Page), false);
    }

    /// <summary>A row, or null while it is on its way.</summary>
    public GridRow? Row(int index)
    {
        if (index < 0 || !_pages.TryGetValue(index / Page, out var page) || page.Page.Rows.ElementAtOrDefault(index % Page) is not { } cells) return null;
        return new([.. cells.Select(GridCell.Of)], page.Cut.Contains(index % Page) ? page.Cut[index % Page].ToHashSet() : null);
    }

    /// <summary>The columns and the values of its primary key; null where the table has none.</summary>
    public IReadOnlyList<(string Column, string Value)>? Key(int index)
    {
        if (Columns == null || Row(index) is not { } row) return null;
        var key = Columns.Select((one, i) => (one, row.Cells.ElementAtOrDefault(i).Text)).Where(one => one.one.Pk == true).ToArray();
        return key.Length == 0 || key.Any(one => one.Text == null) ? null : [.. key.Select(one => (one.one.Name, one.Text!))];
    }

    /// <summary>
    /// A row with its long values whole. Without a key it is found by its place, where another one may stand by now: then there
    /// is none.
    /// </summary>
    public async Task<GridRow?> Whole(int index)
    {
        if (Row(index) is not { } here) return null;
        if (here.Cut == null) return here;
        var asked = Key(index) is { } key
            ? new RowsAsked(table.Id, 0, 1, Filters: [.. key.Select(one => new DataFilter(one.Column, "eq", one.Value))], Full: true, Counts: false)
            : new RowsAsked(table.Id, index, 1, Sort, Filters, Full: true, Counts: false);
        RowsPage read;
        try { read = Plain(await source.Rows(asked)); }
        catch (LogUnread) { return null; }
        if (read.Rows.FirstOrDefault() is not { } cells || cells.Count != here.Cells.Count) return null;
        for (var i = 0; i < cells.Count; i++)
        {
            if (here.IsCut(i) ? cells[i]?.StartsWith(here.Cells[i].Text ?? "", StringComparison.Ordinal) != true : cells[i] != here.Cells[i].Text) return null;
        }
        return new([.. cells.Select(GridCell.Of)]);
    }

    /// <summary>These rows with their long values whole, or null when one of them cannot be read.</summary>
    public async Task<IReadOnlyList<GridRow>?> Whole(IEnumerable<int> rows)
    {
        var here = rows.Select(one => (At: one, Row: Row(one))).Where(one => one.Row != null).ToArray();
        // Only those that are cut are asked for, a few at once.
        foreach (var some in Enumerable.Range(0, here.Length).Where(i => here[i].Row!.Cut != null).Chunk(8))
        {
            var read = await Task.WhenAll(some.Select(i => Whole(here[i].At)));
            if (read.Contains(null)) return null;
            foreach (var (i, row) in some.Zip(read)) here[i].Row = row;
        }
        return [.. here.Select(one => one.Row!)];
    }
}
