using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Data;
using Servera.Core.Log;
using Servera.Core.Model;
using Servera.Look;
using Servera.Pages;

namespace Servera.Data;

/// <summary>The tables of a PostgreSQL, a MySQL or a MariaDB, and the rows of the open one.</summary>
internal sealed partial class TableBrowse : DataBrowse
{
    /// <summary>More names than this have a search, and so many tables are kept as they were left.</summary>
    private const int Few = 12, Kept = 5;
    /// <summary>The widths somebody gave the columns of a table, as long as the app runs.</summary>
    private static readonly Dictionary<(Guid Service, Guid? Environment, string Table), Dictionary<string, double>> Widths = [];
    private readonly (Guid Service, Guid? Environment) _key;
    private readonly NameList _list;
    private readonly FindField _find;
    private readonly Grid _names = new() { RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = new(1, GridUnitType.Star) } } };
    private readonly TextBlock _none = Text.Say("No name matches", ink: "fg-muted");
    private readonly DataGrid _grid = new();
    private readonly FilterTokens _tokens = new();
    /// <summary>The conditions, where the line over it has no room for them, and the rows or what there is in their place.</summary>
    private readonly Grid _open = new() { RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = new(1, GridUnitType.Star) } } };
    private readonly Border _said = new();
    private readonly List<Table> _known = [];
    private IReadOnlyList<DataTable>? _tables;
    private string? _failure;
    private bool _asking, _focused;
    private Table? _now;
    private int _takes;
    private RowPage? _row;

    /// <summary>A table as someone left it.</summary>
    private sealed record Table(TableRows Rows)
    {
        public (double X, double Y, GridSpot? Spot) At { get; set; }
        /// <summary>Its rows are others now, and are seen from the first.</summary>
        public bool Anew { get; set; }
        public Action? Listens { get; set; }
    }

    public TableBrowse(OpenService service, Route route) : base(service, route, 232)
    {
        _key = (service.Item.Service.Id, service.Project.Environment);
        _list = new("Tables", Choose);
        _find = new("Search tables", "Search", _ => { Names(); _list.Top(); }, () => { if (Found().FirstOrDefault() is { } first) Choose(first.Id); }) { Margin = new(20, 0, 12, 8), Visibility = Visibility.Collapsed };
        (_none.Margin, _none.VerticalAlignment, _none.Visibility) = (new(34, 8, 12, 0), VerticalAlignment.Top, Visibility.Collapsed);
        foreach (var part in new FrameworkElement[] { _list, _none }) Grid.SetRow(part, 1);
        foreach (var part in new FrameworkElement[] { _find, _list, _none }) _names.Children.Add(part);
        foreach (var part in new FrameworkElement[] { _grid, _said }) { Grid.SetRow(part, 1); _open.Children.Add(part); }
        _grid.Sees = (from, to) => _now?.Rows.Show(from, to);
        _grid.Opens = Open;
        _grid.Copies = spot => _ = Copy(spot);
        _grid.Menu = Menu;
        _grid.Card = Card;
        Say(null, true);
    }

    public override FrameworkElement? Middle => Wide ? _tokens : null;

    protected override string Word(string id) => _tables?.FirstOrDefault(one => one.Id == id)?.Name ?? id[(id.IndexOf('.') + 1)..];

    // MARK: The names

    public override async Task Load()
    {
        if (_asking) return;
        _asking = true;
        Told();
        try { (_tables, _failure) = (await Source.Tables(), null); }
        // What was read stays.
        catch (LogUnread e) { _failure = e.Message; }
        _asking = false;
        var before = _now;
        Names();
        Lay();
        // One that was just opened is being read already.
        if (_now is { } now && now == before) await now.Rows.Reload();
        Told();
    }

    private DataTable[] Found() => [.. (_tables ?? []).Where(one => _find.Value.Trim() is not { Length: > 0 } typed || one.Name.Contains(typed, StringComparison.OrdinalIgnoreCase) || one.Id.Contains(typed, StringComparison.OrdinalIgnoreCase))];

    private void Names()
    {
        var found = Found();
        var several = _tables?.Select(one => one.Schema).Distinct().Count() > 1;
        _find.Visibility = _tables?.Count > Few ? Visibility.Visible : Visibility.Collapsed;
        _none.Visibility = found.Length == 0 && _tables?.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var rows = new List<NameRow>();
        foreach (var schema in found.GroupBy(one => one.Schema))
        {
            if (several) rows.Add(new($"{schema.Key}.", schema.Key, Heading: true));
            rows.AddRange(schema.Select(one => new NameRow(one.Id, one.Name, Word: one.Word)));
        }
        _list.Say(rows);
    }

    protected override (FrameworkElement? Names, FrameworkElement? Open) Parted()
    {
        if (_tables == null) return _failure == null ? (Bones(96, 128, 80, 112, 64), Turn(null)) : (null, new EmptyPage("The tables could not be read", _failure, ("Try Again", () => { _failure = null; Lay(); _ = Load(); })));
        if (_tables.Count == 0) return (null, new EmptyPage("No tables yet"));
        var id = Asked ?? (Wide ? _tables.FirstOrDefault(one => one.Id == Last)?.Id ?? DataTable.First(_tables)?.Id : null);
        _list.Open = id;
        return (_names, id == null ? null : Turn(id));
    }

    // MARK: The open table

    private Grid Turn(string? id)
    {
        var table = _tables?.FirstOrDefault(one => one.Id == id);
        if (_now != null && _now.Rows.Table.Id != table?.Id) _now.At = _grid.At;
        if (_now == null || _now.Rows.Table.Id != table?.Id)
        {
            Shut();
            _now = table == null ? null : Known(table);
            if (_now is { } now)
            {
                Last = table!.Id;
                if (!Widths.TryGetValue((_key.Service, _key.Environment, table.Id), out var own)) Widths[(_key.Service, _key.Environment, table.Id)] = own = [];
                Rows();
                _grid.Own = own;
                if (now.Rows.Columns != null) _grid.Go(now.At); else now.Anew = true;
                if (now.Rows.Columns == null && !now.Rows.Busy) _ = now.Rows.Reload();
            }
            else Rows();
        }
        // In a narrow window the conditions are a line of their own.
        _tokens.Margin = Wide ? new(0) : new(16, 0, 16, 10);
        if (Wide) _open.Children.Remove(_tokens);
        _grid.Wide = Wide;
        return _open;
    }

    protected override void Laid() { if (!Wide && !_open.Children.Contains(_tokens)) _open.Children.Add(_tokens); }

    private Table Known(DataTable table)
    {
        if (_known.FirstOrDefault(one => one.Rows.Table.Id == table.Id) is { } known) _known.Remove(known);
        else
        {
            known = new(new(Source, table));
            known.Listens = () => { if (known == _now) Rows(); };
            known.Rows.Changed += known.Listens;
        }
        _known.Add(known);
        if (_known.Count > Kept) { _known[0].Rows.Changed -= _known[0].Listens; _known[0].Rows.Stop(); _known.RemoveAt(0); }
        return known;
    }

    /// <summary>What there is to see of the open table now.</summary>
    private void Rows()
    {
        var rows = _now?.Rows;
        Told();
        _tokens.Say(rows?.Filters ?? Array.Empty<DataFilter>(), Column, filters => Ask(() => _now!.Rows.Filter(filters)));
        UIElement? said = null;
        if (rows == null) said = _tables == null ? Waiting() : new EmptyPage("This table is gone");
        else if (rows.Failure is { } why) said = new EmptyPage($"{rows.Table.Name} could not be read", why, rows.Filters.Count > 0 ? ("Clear Filters", Clear) : ("Try Again", () => _ = rows.Reload()));
        else if (rows.Columns == null) said = _said.Child is StackPanel bones ? bones : Waiting();
        // The names stay over it.
        else if (rows.Count == 0 && !rows.Waiting) said = rows.Filters.Count > 0 ? new EmptyPage("No row matches", way: ("Clear Filters", Clear)) : new EmptyPage("No rows yet");
        var here = rows is { Columns: not null, Failure: null };
        if (_said.Child != said) _said.Child = said;
        (_said.Visibility, _grid.Visibility) = (said == null ? Visibility.Collapsed : Visibility.Visible, here ? Visibility.Visible : Visibility.Collapsed);
        _said.Margin = new(0, here ? 40 : 0, 0, 0);
        if (!here) return;
        var sort = rows!.Sort is { } order && rows.Look.ToList().FindIndex(one => one.Name == order.Column) is >= 0 and var at ? (at, order.Desc) : ((int, bool)?)null;
        _grid.Say(new(rows.Look, rows.Count, rows.Row, sort, rows.Waiting));
        if (_now!.Anew && !rows.Waiting)
        {
            _now.Anew = false;
            _grid.Go((_grid.At.X, 0, null));
            // The keys begin on the rows, unless somebody has them elsewhere.
            if (!_focused && Wide) { _focused = true; _grid.Focus(FocusState.Programmatic); }
        }
        _row?.Show();
    }

    private void Told() => Say(_now?.Rows is { Waiting: false, Failure: null } rows ? rows.Words : null, _asking || _now?.Rows.Busy == true);

    private (DataKind, IReadOnlyList<string>?) Column(string name)
    {
        var at = _now?.Rows.Look.ToList().FindIndex(one => one.Name == name) ?? -1;
        return at < 0 ? (DataKind.Other, null) : (_now!.Rows.Look[at].Kind, DataTypes.Choices(_now.Rows.Columns![at].Type));
    }

    /// <summary>The shape of rows, where they will stand.</summary>
    private static StackPanel Waiting()
    {
        var all = new StackPanel { Padding = new(48, 0, 20, 0) }.Named("Loading");
        for (var i = 0; i < 9; i++)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 64, Height = i == 0 ? 40 : 36 };
            for (var col = 0; col < 5; col++) row.Children.Add(Parts.Bone(48 + 24 * ((i * 3 + col * 5) % 4), height: 9));
            all.Children.Add(row);
        }
        return all;
    }

    /// <summary>Other rows, or the same in another order: they are seen from the first.</summary>
    private void Ask(Func<Task> ask)
    {
        if (_now == null) return;
        _now.Anew = true;
        _ = ask();
    }

    private void Clear() => Ask(() => _now!.Rows.Filter(Array.Empty<DataFilter>()));

    private Flyout Card(int col)
    {
        var (rows, column) = (_now!.Rows, _now.Rows.Columns![col]);
        return ColumnCard.Of(rows.Look[col], column.Facts, DataTypes.Choices(column.Type), rows.Sort, sort => Ask(() => rows.Order(sort)), filter => Ask(() => rows.Filter(rows.Filters.With(filter))));
    }

    // MARK: What can be done with rows

    private MenuFlyout Menu(GridSpot spot)
    {
        var (rows, menu) = (_now!.Rows, Parts.Menu());
        if (spot.Whole)
        {
            menu.Items.Add(Parts.Item($"Copy {Format.Plural(spot.Last - spot.First + 1, "Row")}", () => _ = Copy(spot), "Ctrl+C"));
            return menu;
        }
        if (rows.Row(spot.Row) is not { } row) return menu;
        var (cell, column) = (row.Cells.ElementAtOrDefault(spot.Col), rows.Look[spot.Col]);
        if (cell.Text != null) menu.Items.Add(Parts.Item("Copy Value", () => _ = Copy(spot), "Ctrl+C"));
        var same = DataFilter.Same(column.Name, cell.Text);
        if (!row.IsCut(spot.Col) && !cell.IsNone && DataFilter.Conditions(column.Kind).Contains(same.Op)) menu.Items.Add(Parts.Item("Filter by This Value", () => Ask(() => rows.Filter(rows.Filters.With(same)))));
        if (menu.Items.Count > 0) menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Parts.Item("Open Row", () => Open(spot.Row), "Enter"));
        menu.Items.Add(Parts.Item("Copy as JSON", () => _ = Take(rows.Whole(spot.Row), one => GridText.Json(rows.Look, one), "Row copied")));
        return menu;
    }

    private async Task Copy(GridSpot spot)
    {
        var rows = _now!.Rows;
        if (!spot.Whole)
        {
            if (rows.Row(spot.Row)?.Cells.ElementAtOrDefault(spot.Col).Text == null) return;
            await Take(rows.Whole(spot.Row), one => one.Cells[spot.Col].Text!, "Value copied");
            return;
        }
        var all = Enumerable.Range(spot.First, spot.Last - spot.First + 1);
        var here = all.Count(one => rows.Row(one) != null);
        var says = here == spot.Last - spot.First + 1 ? $"{Format.Plural(here, "row")} copied" : $"{Format.Count(here)} of {Format.Plural(spot.Last - spot.First + 1, "row")} copied, those that were read";
        await Take(rows.Whole(all), some => GridText.Sheet(rows.Look, some), says);
    }

    private async Task Take<T>(Task<T?> read, Func<T, string> write, string says) where T : class
    {
        var time = ++_takes;
        await Task.WhenAny(read, Task.Delay(250));
        if (!read.IsCompleted) Tell("Copying…", stays: true);
        var what = await read;
        // Something else was copied since, and is what someone wants to have.
        if (time == _takes) Tell(what == null ? "Could not be read" : Parts.Take(write(what)) ? says : "Could not be copied");
    }

    private void Open(int index)
    {
        var (now, rows) = (_now!, _now!.Rows);
        if (index >= rows.Count) return;
        _grid.Choose(new(index, _grid.Spot is { } spot && spot.Row == index ? spot.Col : 0));
        _row = new(new(rows.Table.Name, rows.Look, () => rows.Count, i => rows.Key(i) is { } key ? string.Join(" · ", key.Select(one => one.Value)) : $"Row {Format.Count(i + 1)}", rows.Row, rows.Whole,
            i => { if (now == _now) _grid.Choose(new(i, _grid.Spot?.Col ?? 0)); }, () => { if (Shut()) _grid.Focus(FocusState.Programmatic); }), index);
        Over(_row);
    }

    /// <summary>The row that is read is closed.</summary>
    private bool Shut()
    {
        if (_row == null) return false;
        _row = null;
        Over(null);
        return true;
    }

    // MARK: The keys

    public override void Search()
    {
        if (_row != null) return;
        // Without a search over the names it is the first column's card that looks for rows.
        if (_find.Visibility == Visibility.Visible && Shows(_names)) _find.Take();
        else if (Shows(_open) && _grid.Visibility == Visibility.Visible) _grid.Press(_grid.Spot?.Col ?? 0);
    }

    public override bool LetGo()
    {
        if (Shut()) { _grid.Focus(FocusState.Programmatic); return true; }
        return Shows(_open) && _grid.LetGo();
    }

    public override void Dress() => _grid.Draw();

    public override void Close()
    {
        foreach (var one in _known) { one.Rows.Changed -= one.Listens; one.Rows.Stop(); }
    }
}
