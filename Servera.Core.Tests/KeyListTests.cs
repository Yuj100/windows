using Servera.Core.Data;
using Servera.Core.Log;

namespace Servera.Core.Tests;

/// <summary>The keys of a Redis, as someone looks for one, and what they hold.</summary>
public class KeyListTests
{
    private static DataKey Key(string name, string type = "string", long ttl = -1) => new(new("text", name.Length, name), KeyName.Hex(name), type, ttl);

    /// <summary>Answers with one page after the other, whatever is looked for.</summary>
    private sealed class Held : IDataSource
    {
        public List<(string Pattern, string Cursor)> Asked { get; } = [];
        public Dictionary<string, KeysPage> Pages { get; } = [];
        public string? Refuses { get; set; }
        public TaskCompletionSource? Wait { get; set; }

        public async Task<KeysPage> Keys(string pattern, string cursor, int limit, CancellationToken stop = default)
        {
            Asked.Add((pattern, cursor));
            if (Wait is { } wait) await wait.Task;
            stop.ThrowIfCancellationRequested();
            return Refuses is { } why ? throw new LogUnread(why) : Pages.GetValueOrDefault($"{pattern} {cursor}") ?? Pages.GetValueOrDefault(cursor) ?? new("0", 0, []);
        }

        public Task<IReadOnlyList<DataTable>> Tables(CancellationToken stop = default) => throw new NotSupportedException();
        public Task<RowsPage> Rows(RowsAsked what, CancellationToken stop = default) => throw new NotSupportedException();
        public Task<KeyDetail?> Key(string hex, CancellationToken stop = default) => throw new NotSupportedException();
    }

    private readonly Clock _clock = new(new(2026, 3, 4, 12, 0, 0, TimeSpan.Zero));
    private readonly Held _held = new();

    private KeyList Open()
    {
        var keys = new KeyList(_held, _clock);
        _clock.Do(() => _ = keys.Reload());
        return keys;
    }

    private static string[] Names(KeyList keys) => [.. keys.Keys!.Select(one => one.Key.Text!)];

    [Fact]
    public void StandByTheirNamesWithTheNumbersInOrder()
    {
        _held.Pages["0"] = new("0", 6, [Key("user:10"), Key("user:2"), Key("job:0c6ad"), Key("job:0c10d"), Key("Cart"), Key("user:2")]);
        var keys = Open();
        Assert.Equal(["Cart", "job:0c10d", "job:0c6ad", "user:2", "user:10"], Names(keys));
        Assert.Equal(("6 keys", false, false), (keys.Words, keys.More, keys.Busy));
    }

    [Fact]
    public void ReadsOnFromWhereItStopped()
    {
        _held.Pages["0"] = new("7", 954, [Key("b"), Key("d")]);
        _held.Pages["7"] = new("0", 954, [Key("a"), Key("d"), Key("c")]);
        var keys = Open();
        Assert.Equal((true, "954 keys"), (keys.More, keys.Words));
        // The end of the list may be come to twice before they are here.
        var wait = _held.Wait = new();
        _clock.Do(() => _ = keys.Further());
        _clock.Do(() => _ = keys.Further());
        _held.Wait = null;
        _clock.Do(() => wait.SetResult());
        Assert.Equal(["a", "b", "c", "d"], Names(keys));
        _clock.Do(() => _ = keys.Further());
        Assert.Equal([("*", "0"), ("*", "7")], _held.Asked);
        // From the start again, only what is there now is.
        _held.Pages["0"] = new("0", 1, [Key("z")]);
        _clock.Do(() => _ = keys.Reload());
        Assert.Equal(["z"], Names(keys));
        Assert.Equal("1 key", keys.Words);
    }

    [Theory]
    [InlineData("", "*")]
    [InlineData("  ", "*")]
    [InlineData(" user ", "*user*")]
    [InlineData("user:*", "user:*")]
    [InlineData("user:?", "user:?")]
    [InlineData("[ab]", "[ab]")]
    public void APartOfANameIsLookedForAnywhereInIt(string typed, string pattern) => Assert.Equal(pattern, KeyList.Pattern(typed));

    [Fact]
    public void AsksOnceSomebodyRestsAndGoesOnUntilSomethingIsFound()
    {
        _held.Pages["*cart* 0"] = new("3", 954, []);
        _held.Pages["*cart* 3"] = new("9", 954, [Key("cart:1")]);
        _held.Pages["*cart* 9"] = new("0", 954, [Key("cart:2")]);
        var keys = Open();
        _clock.Do(() => _ = keys.Find("ca"));
        _clock.Later(0.2);
        _clock.Do(() => _ = keys.Find("cart"));
        _clock.Later(0.2);
        Assert.Single(_held.Asked);
        _clock.Later(0.1);
        Assert.Equal([("*", "0"), ("*cart*", "0"), ("*cart*", "3")], _held.Asked);
        Assert.Equal("more than 1 key", keys.Words);
        _clock.Do(() => _ = keys.Further());
        Assert.Equal("2 keys", keys.Words);
        // The same again is no question.
        _clock.Do(() => _ = keys.FindNow(" cart"));
        Assert.Equal(4, _held.Asked.Count);
        _clock.Do(() => _ = keys.FindNow("none"));
        Assert.Equal((0, false, null), (keys.Keys!.Count, keys.More, keys.Words));
    }

    [Fact]
    public void AnAnswerThatCameTooLateIsNotTaken()
    {
        _held.Pages["*a* 0"] = new("0", 9, [Key("a")]);
        _held.Pages["*b* 0"] = new("0", 9, [Key("b")]);
        var keys = Open();
        var first = _held.Wait = new();
        _clock.Do(() => _ = keys.FindNow("a"));
        _held.Wait = null;
        _clock.Do(() => _ = keys.FindNow("b"));
        _clock.Do(() => first.SetResult());
        Assert.Equal(["b"], Names(keys));
    }

    [Fact]
    public void SaysWhyThereAreNone()
    {
        _held.Refuses = "gone";
        var keys = Open();
        Assert.Equal(("gone", null, false), (keys.Failure, keys.Keys, keys.Busy));
        (_held.Refuses, _held.Pages["0"]) = (null, new("5", 9, [Key("a")]));
        _clock.Do(() => _ = keys.Reload());
        Assert.Null(keys.Failure);
        // The ones that are known stay when no more can be read, but not under another question.
        _held.Refuses = "gone";
        _clock.Do(() => _ = keys.Further());
        Assert.Equal(("gone", 1), (keys.Failure, keys.Keys!.Count));
        _clock.Do(() => _ = keys.FindNow("b"));
        Assert.Equal(("gone", null), (keys.Failure, keys.Keys));
        // And the first question can be asked again.
        _held.Refuses = null;
        _clock.Do(() => _ = keys.FindNow(""));
        Assert.Equal(["a"], Names(keys));
    }

    [Fact]
    public void AnAddressNamesAKeyByItsTextOrItsBytes()
    {
        Assert.Equal("75736572", KeyName.Hex("user"));
        Assert.Equal("c3a9", KeyName.Hex("é"));
        Assert.Equal("ff00", KeyName.Hex("0xff00"));
        Assert.Equal("30784646", KeyName.Hex("0xFF"));
        Assert.Equal("user", KeyName.Address(Key("user")));
        Assert.Equal("0xff00", KeyName.Address(new(new("binary", 2), "ff00", "string")));
        // One that is written like bytes is another key than those bytes.
        var odd = new DataKey(new("text", 6, "0xff00"), "307866663030", "string");
        Assert.Equal("0x307866663030", KeyName.Address(odd));
        Assert.Equal(odd.Hex, KeyName.Hex(KeyName.Address(odd)));
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(7_199_000, "2 hr")]
    [InlineData(7_200_000, "2 hr")]
    [InlineData(5_400_000, "2 hr")]
    [InlineData(3_599_600, "1 hr")]
    [InlineData(90_000, "2 min")]
    [InlineData(45_400, "45 s")]
    [InlineData(400, "0 s")]
    [InlineData(604_800_000, "7 days")]
    [InlineData(86_399_000, "1 day")]
    public void SaysHowLongAKeyStays(long ttl, string? left) => Assert.Equal(left, KeyWords.Left(ttl));

    private static KeyValue Text(string text) => new("text", text.Length, text);
    private static KeyDetail Detail(string type, long size = 2, bool partial = false, long ttl = -1) => new(type, ttl, size, 1229, partial);

    [Fact]
    public void SaysWhatAKeyIs()
    {
        Assert.Equal("hash · 12 fields · 1.2 KB · expires in 3 hr", KeyWords.Facts(Detail("hash", 12, ttl: 3 * 3_600_000)));
        Assert.Equal("sorted set · 1 member · 1.2 KB", KeyWords.Facts(Detail("zset", 1)));
        Assert.Equal("stream · 1,000 entries · 1.2 KB · newest 1 shown", KeyWords.Facts(Detail("stream", 1000, partial: true) with { Entries = [new("1-0")] }));
        Assert.Equal("list · 900 items · 1.2 KB · first 2 shown", KeyWords.Facts(Detail("list", 900, partial: true) with { Items = [Text("a"), Text("b")] }));
        Assert.Equal("string · 2 MB · first 1 KB shown", KeyWords.Facts(Detail("string", 2 * 1024 * 1024, partial: true) with { Value = new("text", 1024, "a") }));
        Assert.Equal("set · 2 members", KeyWords.Facts(Detail("set") with { Memory = -1 }));
        // One that a module brought.
        Assert.Equal("ReJSON-RL · 1.2 KB", KeyWords.Facts(Detail("ReJSON-RL")));
    }

    private static string?[][] Cells(IReadOnlyList<GridRow> rows) => [.. rows.Select(row => row.Cells.Select(one => one.Text ?? one.Word).ToArray())];

    [Fact]
    public void ShowsWhatAKeyHoldsAsAGrid()
    {
        var (columns, rows) = KeyWords.Table(Detail("hash") with { Fields = [[Text("name"), Text("Ada Lovelace")], [Text("logo"), new("image", 24576, Mime: "image/png")]] });
        Assert.Equal([new("field", Kind: DataKind.Text), new("value", Kind: DataKind.Text, Longest: 17)], columns);
        Assert.Equal([["name", "Ada Lovelace"], ["logo", "PNG image · 24 KB"]], Cells(rows));
        Assert.Null(rows[1].Cells[1].Text);

        (columns, rows) = KeyWords.Table(Detail("zset") with { Fields = [[Text("ada"), Text("12.5")]] });
        Assert.Equal(("score", true, "member", false), (columns[0].Name, columns[0].End, columns[1].Name, columns[1].End));
        Assert.Equal([["12.5", "ada"]], Cells(rows));

        (columns, rows) = KeyWords.Table(Detail("list") with { Items = [Text("a"), Text("b")] });
        Assert.Equal([["0", "a"], ["1", "b"]], Cells(rows));
        Assert.True(columns[0].End);

        (columns, rows) = KeyWords.Table(Detail("set") with { Items = [Text("a")] });
        Assert.Equal(("member", "a"), (Assert.Single(columns).Name, rows[0].Cells[0].Text));
    }

    [Fact]
    public void AStreamHasAColumnForEveryField()
    {
        var (columns, rows) = KeyWords.Table(Detail("stream") with { Entries = [new("2-0", [[Text("a"), Text("1")], [Text("b"), Text("2")]]), new("1-0", [[Text("c"), Text("3")], [Text("a"), Text("4")]]), new("0-1")] });
        Assert.Equal(["id", "a", "b", "c"], columns.Select(one => one.Name));
        Assert.Equal([["2-0", "1", "2", null], ["1-0", "4", null, "3"], ["0-1", null, null, null]], Cells(rows));
        Assert.True(rows[0].Cells[3].IsNone);
    }
}
