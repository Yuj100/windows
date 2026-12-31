using System.Text;
using System.Text.RegularExpressions;
using Servera.Core.Log;

namespace Servera.Core.Data;

/// <summary>The keys of a Redis or a Valkey, as someone looks for one.</summary>
public sealed partial class KeyList(IDataSource source, TimeProvider? clock = null)
{
    /// <summary>So many are read at once.</summary>
    public const int Page = 300;
    private static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(250);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private List<(string Order, DataKey Key)> _found = [];
    private CancellationTokenSource _question = new(), _rest = new();
    private string _pattern = "*", _cursor = "0";
    /// <summary>What the keys here are an answer to.</summary>
    private string? _answered;
    private long _total;

    public event Action? Changed;

    /// <summary>By their names; null until the first answer.</summary>
    public IReadOnlyList<DataKey>? Keys { get; private set; }
    public string? Failure { get; private set; }
    public bool Busy { get; private set; }
    /// <summary>There is more to look through.</summary>
    public bool More => _cursor != "0";

    /// <summary>"954 keys", or while there is more to look through "more than 300 keys".</summary>
    public string? Words => Keys == null || _total == 0 ? null : _answered == "*" ? Format.Plural(_total, "key") : $"{(More ? "more than " : "")}{Format.Plural(Keys.Count, "key")}";

    /// <summary>A part of a name is looked for anywhere in it; a pattern is one already.</summary>
    public static string Pattern(string typed) => typed.Trim() is not { Length: > 0 } text ? "*" : text.AsSpan().ContainsAny("*?[]\\") ? text : $"*{text}*";

    /// <summary>Somebody types, and is asked for once they rest.</summary>
    public async Task Find(string typed)
    {
        _rest.Cancel();
        var rest = _rest = new();
        try { await Task.Delay(Rest, _clock, rest.Token); }
        catch (OperationCanceledException) { return; }
        await FindNow(typed);
    }

    public Task FindNow(string typed)
    {
        _rest.Cancel();
        if (Pattern(typed) == _pattern) return Task.CompletedTask;
        _pattern = Pattern(typed);
        return Reload();
    }

    public Task Reload() => Read("0");

    /// <summary>The next ones.</summary>
    public Task Further() => More && !Busy ? Read(_cursor) : Task.CompletedTask;

    public void Stop()
    {
        _question.Cancel();
        _rest.Cancel();
        Busy = false;
    }

    private async Task Read(string from)
    {
        _question.Cancel();
        var mine = _question = new();
        Busy = true;
        Changed?.Invoke();
        try
        {
            KeysPage page;
            var found = from == "0" ? [] : _found.ToList();
            var known = found.Select(one => one.Key.Hex).ToHashSet();
            var had = found.Count;
            // A look through many keys may well find none: then it goes on until there are some.
            do
            {
                page = await source.Keys(_pattern, from, Page, mine.Token);
                if (mine.IsCancellationRequested) return;
                // The same key may come twice.
                found.AddRange(page.Keys.Where(one => known.Add(one.Hex)).Select(one => (Order(one), one)));
                from = page.Cursor;
            }
            while (found.Count == had && from != "0");
            // SCAN answers in no order, and KEYS, which would, holds everybody else up.
            _found = [.. found.OrderBy(one => one.Item1, StringComparer.InvariantCulture).ThenBy(one => one.Item2.Hex, StringComparer.Ordinal)];
            (Keys, _total, _cursor, Failure) = ([.. _found.Select(one => one.Key)], page.Total, page.Cursor, null);
            _answered = _pattern;
        }
        catch (OperationCanceledException) { return; }
        catch (LogUnread e)
        {
            if (mine.IsCancellationRequested) return;
            Failure = e.Message;
            // Those that were found before are none of what was asked for now.
            if (from == "0" && _pattern != _answered) (Keys, _found, _cursor) = (null, [], "0");
        }
        Busy = false;
        Changed?.Invoke();
    }

    /// <summary>
    /// By their names, user:2 before user:10. The digits in an id like 0c6ad stand among its letters and count as such.
    /// </summary>
    private static string Order(DataKey key) => Numbers().Replace(key.Key.Text ?? key.Hex, number => number.Value.PadLeft(20, '0'));

    [GeneratedRegex(@"(?<![a-z\d])\d{1,19}(?![a-z\d])", RegexOptions.IgnoreCase)]
    private static partial Regex Numbers();
}

/// <summary>A key as an address names it: its text, or 0x and its bytes where they are no text.</summary>
public static partial class KeyName
{
    public static string Hex(string address) => Bytes().IsMatch(address) ? address[2..] : Convert.ToHexStringLower(Encoding.UTF8.GetBytes(address));

    /// <summary>A text that looks like bytes is told by its bytes, or it would be another key's.</summary>
    public static string Address(DataKey key) => key.Key.Text is { } text && !Bytes().IsMatch(text) ? text : $"0x{key.Hex}";

    [GeneratedRegex("^0x(?:[0-9a-f]{2})+$")]
    private static partial Regex Bytes();
}

/// <summary>What keys hold, in words and as a grid shows it.</summary>
public static class KeyWords
{
    public static string Type(string type) => type == "zset" ? "sorted set" : type;

    /// <summary>How long it stays, about, in its largest unit; null when it stays.</summary>
    public static string? Left(long ttl)
    {
        if (ttl < 0) return null;
        long[] units = [86_400_000, 3_600_000, 60_000, 1000];
        // Two hours are still two hours a moment after they were set.
        for (var i = 0; i < units.Length; i++) if (Near(units[Math.Min(i + 1, 3)]) >= units[i]) return Format.Duration(TimeSpan.FromMilliseconds(Near(units[i])));
        return Format.Duration(TimeSpan.Zero);
        double Near(long unit) => Math.Round((double)ttl / unit, MidpointRounding.AwayFromZero) * unit;
    }

    /// <summary>"hash · 12 fields · 1.2 KB · expires in 3 hr".</summary>
    public static string Facts(KeyDetail key)
    {
        var part = key.Type switch { "hash" => "field", "list" => "item", "set" or "zset" => "member", "stream" => "entry", _ => null };
        var all = new List<string> { Type(key.Type) };
        if (part != null) all.Add(part == "entry" && key.Size != 1 ? $"{Format.Count(key.Size)} entries" : Format.Plural(key.Size, part));
        if (key.Type == "string") all.Add(Format.Bytes(key.Size)); else if (key.Memory >= 0) all.Add(Format.Bytes(key.Memory));
        if (key.Partial) all.Add(part == null ? $"first {Format.Bytes(key.Value?.Bytes ?? 0)} shown" : $"{(part == "entry" ? "newest" : "first")} {Format.Count(key.Fields?.Count ?? key.Items?.Count ?? key.Entries?.Count ?? 0)} shown");
        if (Left(key.Ttl) is { } left) all.Add($"expires in {left}");
        return string.Join(" · ", all);
    }

    /// <summary>Its fields, items, members or entries.</summary>
    public static (IReadOnlyList<GridColumn> Columns, IReadOnlyList<GridRow> Rows) Table(KeyDetail key)
    {
        var pairs = (key.Fields ?? []).Where(one => one.Count == 2);
        switch (key.Type)
        {
            case "hash": return Made(["field", "value"], pairs.Select(one => new[] { Of(one[0]), Of(one[1]) }));
            case "zset": return Made(["score", "member"], pairs.Select(one => new[] { Of(one[1]), Of(one[0]) }), counts: true);
            case "list": return Made(["index", "value"], (key.Items ?? []).Select((one, i) => new[] { new GridCell($"{i}"), Of(one) }), counts: true);
            case "stream":
                var entries = (key.Entries ?? []).Select(one => (one.Id, Fields: (one.Fields ?? []).Where(pair => pair.Count == 2).GroupBy(pair => pair[0].Text ?? pair[0].Words).ToDictionary(pair => pair.Key, pair => Of(pair.Last()[1])))).ToArray();
                var names = entries.SelectMany(one => one.Fields.Keys).Distinct().ToArray();
                return Made(["id", .. names], entries.Select(one => new[] { new GridCell(one.Id) }.Concat(names.Select(name => one.Fields.GetValueOrDefault(name))).ToArray()));
            default: return Made(["member"], (key.Items ?? []).Select(one => new[] { Of(one) }));
        }

        static GridCell Of(KeyValue value) => value.Text is { } text ? new(text) : new(null, value.Words);

        static (IReadOnlyList<GridColumn>, IReadOnlyList<GridRow>) Made(string[] names, IEnumerable<GridCell[]> cells, bool counts = false)
        {
            GridRow[] rows = [.. cells.Select(one => new GridRow(one))];
            return ([.. names.Select((name, i) => new GridColumn(name, Kind: counts && i == 0 ? DataKind.Number : DataKind.Text, Longest: rows.Take(200).Select(row => (row.Cells[i].Text ?? row.Cells[i].Word)?.Length ?? 4).Append(4).Max()))], rows);
        }
    }
}
