using Servera.Core.Data;
using Servera.Core.Log;

namespace Servera.Core.Tests;

/// <summary>The rows of a table, as someone scrolls through them, orders them and looks for some.</summary>
public class TableRowsTests
{
    /// <summary>A table that knows what it was asked, and answers at once or when it is told to.</summary>
    private sealed class Held(int count) : IDataSource
    {
        public List<RowsAsked> Asked { get; } = [];
        public string? Refuses { get; set; }
        public bool Slow { get; set; }
        /// <summary>It answers although nobody waits any more.</summary>
        public bool Deaf { get; set; }
        public long? Told { get; set; }
        public bool Exact { get; set; } = true;
        public int Count { get; set; } = count;
        public IReadOnlyList<DataColumn> Columns { get; set; } = [new("id", "bigint", Pk: true), new("ok", "boolean"), new("note", "text")];
        public Func<int, string?[]> Row { get; set; } = i => [$"{i}", i % 2 == 0 ? "t" : "f", null];
        public Queue<TaskCompletionSource> Waits { get; } = [];

        public async Task<RowsPage> Rows(RowsAsked what, CancellationToken stop = default)
        {
            Asked.Add(what);
            if (Slow)
            {
                var wait = new TaskCompletionSource();
                Waits.Enqueue(wait);
                await wait.Task;
            }
            if (!Deaf) stop.ThrowIfCancellationRequested();
            if (Refuses is { } why) throw new LogUnread(why, refused: true);
            var rows = Enumerable.Range(0, Count).Skip((int)what.Offset).Take(what.Limit).Select(Row).ToArray();
            return new(Columns, rows, what.Full ? null : [.. rows.SelectMany((row, i) => row.Select((one, col) => (one, col)).Where(one => one.one?.Length > 20).Select(one => new[] { i, one.col }))], what.Counts ? Told ?? Count : 0, Exact);
        }

        public Task<IReadOnlyList<DataTable>> Tables(CancellationToken stop = default) => throw new NotSupportedException();
        public Task<KeysPage> Keys(string pattern, string cursor, int limit, CancellationToken stop = default) => throw new NotSupportedException();
        public Task<KeyDetail?> Key(string hex, CancellationToken stop = default) => throw new NotSupportedException();
    }

    private readonly Clock _clock = new(new(2026, 3, 4, 12, 0, 0, TimeSpan.Zero));

    private TableRows Open(Held held)
    {
        var rows = new TableRows(held, new("public", "orders"), _clock);
        _clock.Do(() => _ = rows.Reload());
        return rows;
    }

    private void Show(TableRows rows, int from, int to, double rest = 0.09)
    {
        _clock.Do(() => rows.Show(from, to));
        _clock.Later(rest);
    }

    [Fact]
    public void TheFirstRowsTellHowManyThereAre()
    {
        var held = new Held(250);
        var rows = Open(held);
        Assert.Equal((250, true, "250 rows", false, false), (rows.Count, rows.Sure, rows.Words, rows.Busy, rows.Waiting));
        Assert.Equivalent(new RowsAsked("public.orders", 0, 100, null, []), Assert.Single(held.Asked));
        Assert.Equal([new("id", "bigint", DataKind.Number), new("ok", "boolean", DataKind.Boolean, 5), new("note", "text", DataKind.Text)], rows.Look);
        // PostgreSQL's t and f are true and false.
        Assert.Equal([new("1"), new("false"), GridCell.Null], rows.Row(1)!.Cells);
        Assert.Null(rows.Row(100));
        Assert.Null(rows.Row(-1));
    }

    [Fact]
    public void ReadsWhatIsSeenOnceScrollingRests()
    {
        var held = new Held(1000);
        var rows = Open(held);
        Show(rows, 20, 60);
        Assert.Single(held.Asked);
        Show(rows, 150, 190, rest: 0.05);
        Show(rows, 380, 420, rest: 0.05);
        Assert.Single(held.Asked);
        _clock.Later(0.05);
        Assert.Equal([0, 300, 400], held.Asked.Select(one => one.Offset));
        Assert.Equal([true, false, false], held.Asked.Select(one => one.Counts));
        Assert.Equal("420", rows.Row(420)!.Cells[0].Text);
        Show(rows, 380, 420);
        Assert.Equal(3, held.Asked.Count);
        // Beyond the end there is nothing to ask for.
        Show(rows, 990, 1200);
        Assert.Equal([0, 300, 400, 900], held.Asked.Select(one => one.Offset));
        Assert.Equal((1000, true), (rows.Count, rows.Sure));
    }

    [Fact]
    public void BytesAreAsWideAsTheWordsForThem()
    {
        var held = new Held(1) { Columns = [new("file", "bytea")], Row = _ => ["\\x" + new string('a', 400)] };
        Assert.Equal([new("file", "bytea", DataKind.Binary, 22)], Open(held).Look);
    }

    [Fact]
    public void AHighWindowSeesSeveralPages()
    {
        var held = new Held(1000);
        Show(Open(held), 0, 250);
        Assert.Equal([0, 100, 200], held.Asked.Select(one => one.Offset));
    }

    [Fact]
    public void RowsOfTheOldOrderThatComeLateAreNotKept()
    {
        var held = new Held(500);
        var rows = Open(held);
        (held.Slow, held.Deaf) = (true, true);
        Show(rows, 200, 240);
        _clock.Do(() => _ = rows.Order(new("id", Desc: true)));
        var (old, first) = (held.Waits.Dequeue(), held.Waits.Dequeue());
        _clock.Do(() => first.SetResult());
        Assert.False(rows.Waiting);
        _clock.Do(() => old.SetResult());
        Assert.Null(rows.Row(200));
        // They are asked for anew.
        Show(rows, 200, 240);
        Assert.Equal([0, 200, 0, 200], held.Asked.Select(one => one.Offset));
    }

    [Fact]
    public void PagesFarFromWhatIsSeenAreLetGo()
    {
        var rows = Open(new Held(10_000));
        for (var i = 1; i < TableRows.Keeps; i++) Show(rows, i * 100, i * 100 + 10);
        Assert.NotNull(rows.Row(100));
        Show(rows, 6000, 6010);
        Assert.Null(rows.Row(100));
        Assert.Null(rows.Row(3999));
        Assert.NotNull(rows.Row(4000));
        // The first ones stay: they are what the grid opens with.
        Assert.NotNull(rows.Row(0));
        Show(rows, 100, 110);
        Assert.NotNull(rows.Row(100));
    }

    [Fact]
    public void RowsFromBeforeStayUntilTheirNewOrderIsHere()
    {
        var held = new Held(500);
        var rows = Open(held);
        held.Slow = true;
        _clock.Do(() => _ = rows.Order(new("id", Desc: true)));
        Assert.Equal((true, true, "0"), (rows.Waiting, rows.Busy, rows.Row(0)?.Cells[0].Text));
        // Nothing more of the old order is read.
        Show(rows, 200, 240);
        Assert.Equal(2, held.Asked.Count);
        held.Row = i => [$"{499 - i}", null, null];
        _clock.Do(() => _ = rows.Filter([new("id", "gt", "3")]));
        // The answer to the first question comes last, and is no longer wanted.
        var (first, second) = (held.Waits.Dequeue(), held.Waits.Dequeue());
        _clock.Do(() => second.SetResult());
        Assert.Equal((false, false, "499"), (rows.Waiting, rows.Busy, rows.Row(0)?.Cells[0].Text));
        held.Row = i => ["old", null, null];
        _clock.Do(() => first.SetResult());
        Assert.Equal("499", rows.Row(0)?.Cells[0].Text);
        Assert.Equal(new DataSort("id", Desc: true), held.Asked[^1].Sort);
        Assert.Equal([new("id", "gt", "3")], held.Asked[^1].Filters!);
    }

    [Fact]
    public void SaysWhyThereIsNoAnswerAndForgetsItWithTheNext()
    {
        var held = new Held(5) { Refuses = "Permission denied" };
        var rows = Open(held);
        Assert.Equal(("Permission denied", null, null, false), (rows.Failure, rows.Columns, rows.Words, rows.Busy));
        held.Refuses = null;
        _clock.Do(() => _ = rows.Reload());
        Assert.Equal((null, 5), (rows.Failure, rows.Count));
        held.Refuses = "Invalid input syntax";
        _clock.Do(() => _ = rows.Filter([new("id", "gt", "abc")]));
        Assert.Equal(("Invalid input syntax", false), (rows.Failure, rows.Waiting));
        held.Refuses = null;
        _clock.Do(() => _ = rows.Filter([]));
        Assert.Null(rows.Failure);
    }

    [Fact]
    public void APageThatFailedIsAskedForAgain()
    {
        var held = new Held(500);
        var rows = Open(held);
        held.Refuses = "gone";
        Show(rows, 200, 240);
        Assert.Null(rows.Failure);
        held.Refuses = null;
        Show(rows, 200, 240);
        Assert.NotNull(rows.Row(200));
    }

    [Fact]
    public void AnEstimateIsCorrectedByWhatIsThere()
    {
        // The table grew since it was estimated.
        var held = new Held(420) { Told = 150, Exact = false };
        var rows = Open(held);
        Assert.Equal((200, false, "about 200 rows"), (rows.Count, rows.Sure, rows.Words));
        Show(rows, 110, 150);
        Assert.Equal((300, false), (rows.Count, rows.Sure));
        Show(rows, 200, 240);
        Show(rows, 300, 340);
        Show(rows, 400, 420);
        Assert.Equal((420, true, "420 rows"), (rows.Count, rows.Sure, rows.Words));
    }

    [Fact]
    public void ALargeEstimateIsToldShort()
    {
        var rows = Open(new Held(200) { Told = 1_234_567, Exact = false });
        Assert.Equal((1_234_567, "about 1.2M rows"), (rows.Count, rows.Words));
        // Scrolled to where nothing is, the end is somewhere before.
        Show(rows, 900_000, 900_040);
        Assert.Equal((1_234_567, false), (rows.Count, rows.Sure));
        Assert.Equal("1,234,567 rows", Open(new Held(200) { Told = 1_234_567 }).Words);
    }

    [Fact]
    public void WithAConditionAnEstimateSaysNothing()
    {
        var held = new Held(250) { Told = 1_000_000, Exact = false };
        var rows = Open(held);
        _clock.Do(() => _ = rows.Filter([new("id", "gt", "3")]));
        Assert.Equal((200, "more than 200 rows"), (rows.Count, rows.Words));
        Show(rows, 150, 200);
        Assert.Equal((300, "more than 300 rows"), (rows.Count, rows.Words));
        Show(rows, 250, 290);
        Assert.Equal((250, "250 rows"), (rows.Count, rows.Words));
        held.Count = 0;
        _clock.Do(() => _ = rows.Reload());
        Assert.Equal((0, true, null), (rows.Count, rows.Sure, rows.Words));
        held.Count = 1;
        _clock.Do(() => _ = rows.Reload());
        Assert.Equal("1 row", rows.Words);
    }

    private static readonly string Long = new('x', 30);

    private Held WithLong() => new(3) { Row = i => [$"{i}", "t", i == 1 ? Long[..25] : "short"] };

    [Fact]
    public void ReadsALongValueWholeByItsKey()
    {
        var held = WithLong();
        var rows = Open(held);
        Assert.Equal((true, false, null), (rows.Row(1)!.IsCut(2), rows.Row(1)!.IsCut(0), rows.Row(0)!.Cut));
        held.Row = i => ["1", "t", Long];
        var whole = Ask(rows.Whole(1));
        Assert.Equal((Long, null, "true"), (whole!.Cells[2].Text, whole.Cut, whole.Cells[1].Text));
        var asked = held.Asked[^1];
        Assert.Equal((0, 1, true, false, new DataFilter("id", "eq", "1")), (asked.Offset, asked.Limit, asked.Full, asked.Counts, Assert.Single(asked.Filters!)));
        // What is whole already is not asked for.
        Assert.Equal("0", Ask(rows.Whole(0))!.Cells[0].Text);
        Assert.Equal(2, held.Asked.Count);
        Assert.Null(Ask(rows.Whole(7)));
    }

    [Fact]
    public void WithoutAKeyAnotherRowInItsPlaceIsNotTakenForIt()
    {
        var held = WithLong();
        held.Columns = [.. held.Columns.Select(one => one with { Pk = null })];
        var rows = Open(held);
        Assert.Null(rows.Key(1));
        held.Row = i => [$"{i}", "t", Long];
        Assert.Equal(Long, Ask(rows.Whole(1))!.Cells[2].Text);
        Assert.Equal((1, 1), (held.Asked[^1].Offset, held.Asked[^1].Limit));
        held.Row = i => ["9", "t", Long];
        Assert.Null(Ask(rows.Whole(1)));
        held.Row = i => ["1", "t", new('y', 30)];
        Assert.Null(Ask(rows.Whole(1)));
        held.Refuses = "gone";
        Assert.Null(Ask(rows.Whole(1)));
    }

    [Fact]
    public void ReadsSomeRowsWholeOrNone()
    {
        var held = WithLong();
        var rows = Open(held);
        held.Row = i => [$"{1}", "t", Long];
        Assert.Equal(["short", Long, "short"], Ask(rows.Whole([0, 1, 2, 3]))!.Select(one => one.Cells[2].Text));
        held.Count = 0;
        Assert.Null(Ask(rows.Whole([0, 1, 2])));
    }

    [Fact]
    public void OnlyRowsThatAreCutAreReadAgainAndAFewAtOnce()
    {
        var held = new Held(100) { Columns = [new("id", "bigint"), new("note", "text")], Row = i => [$"{i}", i % 5 == 0 ? new('x', 40) : "short"] };
        var rows = Open(held);
        held.Slow = true;
        Task<IReadOnlyList<GridRow>?>? read = null;
        _clock.Do(() => read = rows.Whole(Enumerable.Range(0, 100)));
        Assert.Equal(8, held.Waits.Count);
        while (held.Waits.TryDequeue(out var one)) _clock.Do(() => one.SetResult());
        Assert.Equal(1 + 20, held.Asked.Count);
        Assert.Equal(100, Ask(read!)!.Count);
    }

    [Fact]
    public void AKeyMayHaveSeveralColumns()
    {
        var held = new Held(2) { Columns = [new("a", "text", Pk: true), new("n", "text"), new("b", "text", Pk: true)], Row = i => [$"a{i}", "n", i == 0 ? "b" : null] };
        var rows = Open(held);
        Assert.Equal([("a", "a0"), ("b", "b")], rows.Key(0)!);
        Assert.Null(rows.Key(1));
    }

    [Fact]
    public void WhatIsClosedAsksNothingMore()
    {
        var held = new Held(500);
        var rows = Open(held);
        _clock.Do(() => rows.Show(200, 240));
        rows.Stop();
        _clock.Later(1);
        Assert.Single(held.Asked);
    }

    /// <summary>The held one answers at once.</summary>
    private static T Ask<T>(Task<T> task)
    {
        Assert.True(task.IsCompleted);
        return task.GetAwaiter().GetResult();
    }
}
