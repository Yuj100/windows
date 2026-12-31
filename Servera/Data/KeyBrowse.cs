using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Servera.Core;
using Servera.Core.Data;
using Servera.Core.Log;
using Servera.Core.Model;
using Servera.Look;
using Servera.Pages;

namespace Servera.Data;

/// <summary>The keys of a Redis or a Valkey, found by a part of their name, and what the open one holds.</summary>
internal sealed partial class KeyBrowse : DataBrowse
{
    /// <summary>The end of a long name stays when it is no longer than this.</summary>
    private const int End = 14;
    /// <summary>The widths somebody gave the columns, for each type of key, as long as the app runs.</summary>
    private static readonly Dictionary<string, Dictionary<string, double>> Widths = [];
    private readonly KeyList _keys;
    private readonly NameList _list;
    private readonly FindField _find;
    private readonly Grid _names = new() { RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = new(1, GridUnitType.Star) } } };
    private readonly TextBlock _none = Text.Say("No key matches", ink: "fg-muted");
    private readonly Border _bones = new();
    private readonly Grid _open = new() { RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = new(1, GridUnitType.Star) } } };
    private readonly Grid _line = new() { MinHeight = 40, ColumnSpacing = 12, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } } };
    private readonly Border _place = new();
    private readonly DataGrid _grid = new();
    private readonly Border _held = new();
    private readonly ScrollViewer _way = new() { IsTabStop = false, HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private CancellationTokenSource _question = new();
    /// <summary>The open key, what it holds, or why that is not known.</summary>
    private string? _key, _why;
    private KeyDetail? _detail;
    private IReadOnlyList<GridColumn> _columns = Array.Empty<GridColumn>();
    private IReadOnlyList<GridRow> _rows = Array.Empty<GridRow>();
    private bool _gone, _asking, _anew;
    private RowPage? _row;

    public KeyBrowse(OpenService service, Route route) : base(service, route, 360)
    {
        _keys = new(Source);
        _keys.Changed += Found;
        _list = new("Keys", Choose) { Ends = () => { if (_keys.Failure == null) _ = _keys.Further(); } };
        _find = new("Search keys", "Search, or user:*", typed => { _anew = true; _ = _keys.Find(typed); }, () => _ = First()) { Margin = new(20, 0, 12, 8) };
        (_none.Margin, _none.VerticalAlignment) = (new(34, 8, 12, 0), VerticalAlignment.Top);
        foreach (var part in new FrameworkElement[] { _list, _none, _bones }) Grid.SetRow(part, 1);
        foreach (var part in new FrameworkElement[] { _find, _list, _none, _bones }) _names.Children.Add(part);
        Grid.SetRow(_place, 1);
        _open.Children.Add(_line);
        _open.Children.Add(_place);
        _way.Content = _held;
        _grid.Opens = Open;
        _grid.Copies = Copy;
        _grid.Menu = Menu;
    }

    protected override string Word(string id) => id;

    // MARK: The keys

    public override async Task Load()
    {
        var known = _detail != null || _gone || _why != null;
        await Task.WhenAll(_keys.Reload(), known ? Read() : Task.CompletedTask);
    }

    /// <summary>The first that was found is opened.</summary>
    private async Task First()
    {
        await _keys.FindNow(_find.Value);
        if (_keys.Keys?.FirstOrDefault() is { } first) Choose(KeyName.Address(first));
    }

    private void Found()
    {
        Told();
        if (!_keys.Busy)
        {
            _list.Say([.. (_keys.Keys ?? []).Select(Line)]);
            if (_anew) _list.Top();
            _anew = false;
        }
        Lay();
    }

    private static NameRow Line(DataKey key)
    {
        var name = key.Key.Text;
        // The end is where user:1 and user:2 differ.
        var cut = name is { Length: > 1 } ? name.LastIndexOf(':', name.Length - 2) + 1 : 0;
        return new(KeyName.Address(key), name ?? key.Key.Words, name?.Length - cut <= End ? cut : 0, KeyWords.Left(key.Ttl), KeyWords.Type(key.Type), Code: true, Told: name == null);
    }

    private void Told() => Say(_keys.Words, _keys.Busy || _asking);

    protected override (FrameworkElement? Names, FrameworkElement? Open) Parted()
    {
        var keys = _keys.Keys;
        if (keys == null && _keys.Failure is { } why && _find.Value == "") return (null, new EmptyPage("The keys could not be read", why, ("Try Again", () => _ = _keys.Reload())));
        if (keys is { Count: 0 } && _find.Value.Trim() == "" && !_keys.Busy && Asked == null) return (null, new EmptyPage("No keys yet"));
        _none.Text = _keys.Failure != null && keys == null ? "The keys could not be read" : "No key matches";
        _none.Visibility = !_keys.Busy && keys is null or { Count: 0 } ? Visibility.Visible : Visibility.Collapsed;
        _bones.Child = keys != null || !_keys.Busy ? null : _bones.Child ?? Bones(160, 112, 144, 176, 128, 160);
        var id = Asked ?? (Wide ? Last ?? (keys is { Count: > 0 } ? KeyName.Address(keys[0]) : null) : null);
        _list.Open = id;
        Turn(id);
        return (_names, id == null ? null : _open);
    }

    // MARK: The open key

    private void Turn(string? id)
    {
        if (id != _key)
        {
            Shut();
            (_key, _detail, _why, _gone) = (id, null, null, false);
            _place.Child = null;
            if (id == null) _question.Cancel(); else { Last = id; _ = Read(); }
        }
        Head();
        _grid.Wide = Wide;
        _held.Padding = new(Wide ? 48 : 20, 8, 20, 32);
    }

    private async Task Read()
    {
        _question.Cancel();
        var (mine, key) = (_question = new(), _key!);
        _asking = true;
        Told();
        try
        {
            var asked = Source.Key(KeyName.Hex(key), mine.Token);
            await Task.WhenAny(asked, Task.Delay(150));
            if (!asked.IsCompleted && !mine.IsCancellationRequested && _detail == null) _place.Child = Waiting();
            var read = await asked;
            if (mine.IsCancellationRequested) return;
            var was = _detail;
            (_detail, _gone, _why) = (read, read == null, null);
            // Nobody asked for one that is gone: it was only the last one.
            if (_gone && Asked == null && _keys.Keys is { Count: > 0 } keys && KeyName.Address(keys[0]) != key) { Last = null; Lay(); return; }
            Hold(was);
        }
        catch (OperationCanceledException) { return; }
        catch (LogUnread e)
        {
            if (mine.IsCancellationRequested) return;
            _why = e.Message;
            // What was read stays.
            if (_detail == null) _place.Child = new EmptyPage("The key could not be read", e.Message, ("Try Again", () => _ = Read()));
        }
        finally { if (_question == mine) { _asking = false; Told(); Head(); } }
    }

    /// <summary>What it holds, in the shape its type has.</summary>
    private void Hold(KeyDetail? was)
    {
        // A row that is open goes with what it was in.
        if (_detail is not { } detail) { Shut(); _place.Child = new EmptyPage("This key is gone"); return; }
        if (detail.Type == "string")
        {
            Shut();
            // The same is left as it stands, with what is open in it.
            if (_place.Child == _way && was?.Value == detail.Value && was?.Partial == detail.Partial) return;
            _held.Child = String(detail);
            _way.ChangeView(null, 0, null, disableAnimation: true);
            _place.Child = _way;
            return;
        }
        (_columns, _rows) = KeyWords.Table(detail);
        if (_rows.Count == 0) { Shut(); _place.Child = new EmptyPage("Nothing in it"); return; }
        if (!Widths.TryGetValue(detail.Type, out var own)) Widths[detail.Type] = own = [];
        var rows = _rows;
        _grid.Say(new(_columns, rows.Count, i => rows.ElementAtOrDefault(i)));
        _grid.Own = own;
        _place.Child = _grid;
        if (was == null) _grid.Go();
        _row?.Show();
    }

    private static FrameworkElement String(KeyDetail detail)
    {
        if (detail.Value is not { } value) return ValueView.Word("empty", Ground.Page);
        if (value is { Kind: "image", Base64: { } picture } && Bytes(picture) is { } bytes) return ValueView.Picture(bytes, ValueView.Word(value.Words, Ground.Page));
        var shown = ValueView.Of(new(value.Text, value.Words), DataKind.Other, detail.Partial, Ground.Page);
        if (shown is TextBlock { IsTextSelectionEnabled: true } text) (text.FontSize, text.LineHeight) = (DesignTokens.Type("body"), 22);
        return shown;

        static byte[]? Bytes(string text) { try { return Convert.FromBase64String(text); } catch (FormatException) { return null; } }
    }

    /// <summary>What it is, in a line.</summary>
    private void Head()
    {
        _line.Children.Clear();
        _line.Padding = new(Wide ? 48 : 20, 0, Wide ? 20 : 16, Wide ? 4 : 0);
        _line.Visibility = _detail == null && Wide && !_gone && _why == null || _detail != null ? Visibility.Visible : Visibility.Collapsed;
        if (_key is not { } key) return;
        if (Wide)
        {
            var name = Text.Say(key, weight: FontWeights.Medium);
            (name.FontFamily, name.IsTextSelectionEnabled, name.MaxWidth) = (Text.Code, true, 480);
            ToolTipService.SetToolTip(name, key);
            _line.Children.Add(name);
        }
        if (_detail is not { } detail) return;
        var facts = Text.Say(KeyWords.Facts(detail), "caption", "fg-muted");
        ToolTipService.SetToolTip(facts, facts.Text);
        if (Wide) Grid.SetColumn(facts, 1); else Grid.SetColumnSpan(facts, 2);
        _line.Children.Add(facts);
        var side = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        if (detail is { Type: "string", Partial: false, Value.Text: { Length: > 0 } text }) side.Children.Add(Parts.Copy(text, "Copy Value", Ground.Page));
        var more = Parts.Round(Icons.Ellipsis, "More");
        more.Click += (_, _) =>
        {
            var menu = Parts.Menu();
            menu.Items.Add(Parts.Item("Copy Key", () => Tell(Parts.Take(key) ? "Key copied" : "Could not be copied")));
            menu.ShowAt(more, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight });
        };
        side.Children.Add(more);
        Grid.SetColumn(side, 2);
        _line.Children.Add(side);
    }

    private static StackPanel Waiting()
    {
        var all = new StackPanel { Padding = new(48, 8, 20, 0) }.Named("Loading");
        foreach (var width in new[] { 224, 288, 160, 320, 192 }) all.Children.Add(new Border { Height = 36, Child = Parts.Bone(width) });
        return all;
    }

    // MARK: What can be done with rows

    private MenuFlyout Menu(GridSpot spot)
    {
        var menu = Parts.Menu();
        if (spot.Whole) { menu.Items.Add(Parts.Item($"Copy {Format.Plural(spot.Last - spot.First + 1, "Row")}", () => Copy(spot), "Ctrl+C")); return menu; }
        if (_rows[spot.Row].Cells[spot.Col].Text != null)
        {
            menu.Items.Add(Parts.Item("Copy Value", () => Copy(spot), "Ctrl+C"));
            menu.Items.Add(new MenuFlyoutSeparator());
        }
        menu.Items.Add(Parts.Item("Open Row", () => Open(spot.Row), "Enter"));
        menu.Items.Add(Parts.Item("Copy as JSON", () => Tell(Parts.Take(GridText.Json(_columns, _rows[spot.Row])) ? "Row copied" : "Could not be copied")));
        return menu;
    }

    private void Copy(GridSpot spot)
    {
        var some = _rows.Skip(spot.First).Take(spot.Last - spot.First + 1).ToArray();
        if ((spot.Whole ? GridText.Sheet(_columns, some) : some[0].Cells[spot.Col].Text) is { } text) Tell(!Parts.Take(text) ? "Could not be copied" : spot.Whole ? $"{Format.Plural(some.Length, "row")} copied" : "Value copied");
    }

    private void Open(int index)
    {
        _grid.Choose(new(index, _grid.Spot is { } spot && spot.Row == index ? spot.Col : 0));
        _row = new(new(_key!, _columns, () => _rows.Count, Title,
            i => _rows.ElementAtOrDefault(i), i => Task.FromResult(_rows.ElementAtOrDefault(i)), i => _grid.Choose(new(i, _grid.Spot?.Col ?? 0)), () => { if (Shut()) _grid.Focus(FocusState.Programmatic); }), index);
        Over(_row);
    }

    /// <summary>A field is called by its name, an entry by its time, and an item by its place, which counts from 0.</summary>
    private string Title(int i) => _detail?.Type switch
    {
        "hash" or "stream" => _rows[i].Cells[0].Text ?? _rows[i].Cells[0].Word ?? "",
        "list" => $"Item {i}",
        _ => $"Member {Format.Count(i + 1)}",
    };

    private bool Shut()
    {
        if (_row == null) return false;
        _row = null;
        Over(null);
        return true;
    }

    // MARK: The keys of the keyboard

    public override void Search() { if (_row == null && Shows(_names)) _find.Take(); }

    public override bool LetGo()
    {
        if (Shut()) { _grid.Focus(FocusState.Programmatic); return true; }
        return _place.Child == _grid && Shows(_open) && _grid.LetGo();
    }

    public override void Dress() => _grid.Draw();

    public override void Close()
    {
        _question.Cancel();
        _keys.Changed -= Found;
        _keys.Stop();
    }
}
