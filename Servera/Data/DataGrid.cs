using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Servera.Core.Data;
using Servera.Look;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;
using Canvas = Microsoft.UI.Xaml.Controls.Canvas;

namespace Servera.Data;

/// <summary>What a grid shows.</summary>
/// <param name="Row">A row, or null while it is on its way.</param>
/// <param name="Waits">These are the rows from before, and others are on their way.</param>
internal sealed record GridSays(IReadOnlyList<GridColumn> Columns, int Count, Func<int, GridRow?> Row, (int Col, bool Desc)? Sort = null, bool Waits = false);

/// <summary>
/// Rows and columns, and nothing around them. Only what is in the window is drawn, so a million rows scroll like ten. What moves is
/// an empty room as large as all of them, and the window behind it draws the part it has come to.
/// </summary>
internal sealed partial class DataGrid : UserControl
{
    /// <summary>The room under the last row, and the rows that are asked for above and below the window.</summary>
    private const double Foot = 24;
    private const int Ahead = 6;
    private readonly GridPen _pen = new();
    /// <summary>They are there while the grid is on the screen: one that was taken off it once draws no more.</summary>
    private CanvasVirtualControl? _names, _rows;
    private readonly Grid _named = new(), _under = new();
    private readonly Canvas _room = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    private readonly ScrollViewer _way;
    /// <summary>They lie over what is only drawn, and say what it is.</summary>
    private readonly Border _opener = Clear("Open Row"), _whole = Clear(null);
    private readonly DispatcherTimer _further = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private GridLayout _layout = new([]);
    private GridSays _says = new([], 0, _ => null);
    private IReadOnlyList<double> _natural = [];
    private GridSpot? _spot;
    private GridNear _near = new(Row: -1);
    /// <summary>Where the window is, or is going to be with the next frame.</summary>
    private double _x, _y;
    private (double X, double Y)? _aim;
    private Point? _over;
    /// <summary>The end of a column that is dragged, and how far from the pointer it is.</summary>
    private (int Col, double Off)? _drag;
    private bool _marks;
    private int _meant = -1;

    public DataGrid()
    {
        _way = new()
        {
            Content = _room,
            IsTabStop = false,
            HorizontalScrollMode = ScrollMode.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _room.Children.Add(_opener);
        Grid.SetRow(_under, 1);
        Grid.SetRow(_way, 1);
        Content = new Grid { RowDefinitions = { new() { Height = new(_pen.Row + 4) }, new() { Height = new(1, GridUnitType.Star) } }, Children = { _named, new Canvas { Children = { _whole } }, _under, _way } };
        (IsTabStop, UseSystemFocusVisuals) = (true, false);
        _way.ViewChanged += Moved;
        SizeChanged += (_, _) => Lay();
        _further.Tick += (_, _) => Further();
        ContextRequested += Ask;
        Loaded += (_, _) => Make();
        Unloaded += (_, _) => { if (!IsLoaded) Close(); };
    }

    private static Border Clear(string? hint)
    {
        var clear = new Border { Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent), Visibility = Visibility.Collapsed };
        if (hint != null) ToolTipService.SetToolTip(clear, hint);
        return clear;
    }

    private void Make()
    {
        if (_names != null) return;
        (_names, _rows) = (new(), new());
        _names.RegionsInvalidated += DrawNames;
        _rows.RegionsInvalidated += DrawRows;
        _named.Children.Add(_names);
        _under.Children.Add(_rows);
    }

    /// <summary>Its canvases and whoever listens to them hold each other, and would stay for good.</summary>
    private void Close()
    {
        _further.Stop();
        if (_names == null || _rows == null) return;
        _named.Children.Clear();
        _under.Children.Clear();
        _names.RegionsInvalidated -= DrawNames;
        _rows.RegionsInvalidated -= DrawRows;
        _names.RemoveFromVisualTree();
        _rows.RemoveFromVisualTree();
        (_names, _rows) = (null, null);
    }

    /// <summary>The widths somebody gave its columns, by their names, and that they gave another one.</summary>
    public Dictionary<string, double> Own { get; set { field = value; Lay(); } } = [];
    public Action? Widened { get; set; }
    /// <summary>These rows are in the window, or close to it; the last one is not among them.</summary>
    public Action<int, int>? Sees { get; set; }
    /// <summary>A row is to be read whole.</summary>
    public Action<int>? Opens { get; set; }
    public Action<GridSpot>? Copies { get; set; }
    /// <summary>What can be done with a cell, or with the rows that are chosen.</summary>
    public Func<GridSpot, MenuFlyout?>? Menu { get; set; }
    /// <summary>What a press on a name opens: under it, at this place of the grid.</summary>
    public Func<int, Flyout>? Card { get; set; }

    /// <summary>There is room for things side by side.</summary>
    public bool Wide { get; set { if (field != value) { field = value; Lay(); } } } = true;

    public IReadOnlyList<GridColumn> Columns => _says.Columns;
    public GridLayout Layout => _layout;
    public GridSpot? Spot => _spot;
    /// <summary>Where someone is in it, to come back to.</summary>
    public (double X, double Y, GridSpot? Spot) At => (_x, _y, _spot);

    public void Say(GridSays says)
    {
        var (was, waited) = (_says, _says.Waits);
        _says = says with { Count = Math.Min(says.Count, GridLayout.MostRows) };
        if (!ReferenceEquals(was.Columns, says.Columns)) _natural = [.. says.Columns.Select(one => GridLayout.Natural(_pen.Head(one), one.Longest, _pen.Letter))];
        if (_spot is { } spot && (spot.Last >= _says.Count || spot.Col >= says.Columns.Count)) _spot = null;
        if (says.Waits != waited) _ = Motion.To(_under, "Opacity", says.Waits ? 0.4 : 1, "surface");
        Lay();
    }

    /// <summary>To where someone was, or to the first row.</summary>
    public void Go((double X, double Y, GridSpot? Spot) at = default)
    {
        _spot = at.Spot;
        _near = _near with { Taken = -1 };
        // Only what is laid out can be scrolled.
        UpdateLayout();
        To(at.X, at.Y);
        Draw();
    }

    /// <summary>A cell is chosen, and brought into the window.</summary>
    public void Choose(GridSpot spot)
    {
        if (spot.Row >= _says.Count || spot.Col >= _says.Columns.Count) return;
        Set(spot);
        Reveal(spot.To ?? spot.Row, spot.Col);
    }

    /// <returns>Whether something was chosen, and is not any more.</returns>
    public bool LetGo()
    {
        if (_near.Taken >= 0) { _near = _near with { Taken = -1 }; Draw(); return true; }
        if (_spot is not { } spot) return false;
        Set(spot.Whole ? spot with { To = null } : null);
        return true;
    }

    // MARK: Where it is

    private double Seen => _way.ActualHeight;

    private void Lay()
    {
        if (ActualWidth < 1) return;
        _layout = GridLayout.Of(_says.Columns, _natural, Own, ActualWidth, Wide, _pen.Letter, _pen.Row);
        (_room.Width, _room.Height) = (_layout.Total + GridLayout.After, _says.Count * _layout.Row + Foot);
        // Where it was may be past its end now.
        (_x, _y) = (Math.Clamp(_x, 0, Math.Max(0, _room.Width - ActualWidth)), Math.Clamp(_y, 0, Math.Max(0, _room.Height - Seen)));
        Hover();
        Draw();
        Tell();
    }

    private void Moved(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        var now = (_way.HorizontalOffset, _way.VerticalOffset);
        // On its way to where the keys sent it, it only comes past.
        if (_aim is { } aim && e.IsIntermediate && now != aim) return;
        _aim = null;
        if (now == (_x, _y)) return;
        (_x, _y) = now;
        // The pointer may stand still while the rows move under it.
        Hover();
        Draw();
        Tell();
    }

    private void To(double x, double y)
    {
        (x, y) = (Math.Clamp(x, 0, Math.Max(0, _room.Width - ActualWidth)), Math.Clamp(y, 0, Math.Max(0, _room.Height - Seen)));
        if ((x, y) == (_way.HorizontalOffset, _way.VerticalOffset)) _aim = null;
        else if (_way.ChangeView(x, y, null, disableAnimation: true)) _aim = (x, y);
        if ((x, y) == (_x, _y)) return;
        (_x, _y) = (x, y);
        Hover();
        Draw();
        Tell();
    }

    private void Reveal(int row, int col)
    {
        var (x, y) = _layout.Reveal(row, col, _x, _y, ActualWidth, Seen + _layout.Head);
        To(x, y);
    }

    private void Tell()
    {
        if (_says.Columns.Count == 0) return;
        var (from, to) = _layout.Rows(_y, Seen + _layout.Head, _says.Count, Ahead);
        if (to > from) Sees?.Invoke(from, to);
    }

    // MARK: Drawing

    /// <summary>All of it once more: its colours too, light or dark.</summary>
    public void Draw()
    {
        _names?.Invalidate();
        _rows?.Invalidate();
    }

    /// <summary>On whole points of the screen, or its letters would be drawn between them.</summary>
    private double Snapped(double at) => XamlRoot?.RasterizationScale is { } scale ? Math.Round(at * scale) / scale : at;

    private void DrawNames(CanvasVirtualControl canvas, CanvasRegionsInvalidatedEventArgs e)
    {
        foreach (var region in e.InvalidatedRegions)
        {
            using var to = canvas.CreateDrawingSession(region);
            to.TextAntialiasing = CanvasTextAntialiasing.Grayscale;
            _pen.Names(to, _layout, _says.Columns, _says.Sort, _near, Snapped(_x), ActualWidth);
        }
    }

    private void DrawRows(CanvasVirtualControl canvas, CanvasRegionsInvalidatedEventArgs e)
    {
        foreach (var region in e.InvalidatedRegions)
        {
            using var to = canvas.CreateDrawingSession(region);
            to.TextAntialiasing = CanvasTextAntialiasing.Grayscale;
            to.Clear(Inks.Colour("bg"));
            double x = Snapped(_x), y = Snapped(_y);
            var (from, until) = _layout.Rows(y + region.Top, region.Height + _layout.Head, _says.Count);
            for (var i = from; i < until; i++) _pen.Line(to, _layout, _says.Columns, _says.Row(i), i, _spot, _near.Row == i, Opens != null, x, i * _layout.Row - y, ActualWidth);
        }
    }

    // MARK: The pointer

    private GridHit Hit(Point at) => at.X < 0 || at.Y < 0 || at.X > ActualWidth || at.Y > ActualHeight ? default : _layout.Hit(at.X, at.Y, _x, _y, _says.Count);

    private Rect Capsule(int col) => _pen.Capsule(_layout, _says.Columns[col], col, _x, _says.Sort?.Col == col);

    private void Hover()
    {
        var hit = _over is { } at ? Hit(at) : default;
        var near = _near with
        {
            Row = hit.Part is GridPart.Cell or GridPart.Opener && !_marks ? hit.Row : -1,
            Name = hit.Part == GridPart.Name && _drag == null && Card != null && Capsule(hit.Col).Contains(_over!.Value) ? hit.Col : -1,
            Edge = _drag?.Col ?? (hit.Part == GridPart.Edge ? hit.Col : -1),
        };
        if (hit.Part == GridPart.Opener && Opens != null) Place(_opener, new(_x, hit.Row * _layout.Row, GridLayout.Gutter, _layout.Row)); else _opener.Visibility = Visibility.Collapsed;
        if (near.Name >= 0) Place(_whole, Capsule(near.Name)); else _whole.Visibility = Visibility.Collapsed;
        if (near == _near) return;
        var was = _near;
        _near = near;
        if (near.Name >= 0 && near.Name != was.Name) ToolTipService.SetToolTip(_whole, string.Join(' ', new[] { _says.Columns[near.Name].Name, _says.Columns[near.Name].Type }.OfType<string>()));
        if (was.Edge >= 0 != near.Edge >= 0) ProtectedCursor = InputSystemCursor.Create(near.Edge >= 0 ? InputSystemCursorShape.SizeWestEast : InputSystemCursorShape.Arrow);
        if (_names == null || _rows == null) return;
        if ((was.Name, was.Edge) != (near.Name, near.Edge)) _names.Invalidate();
        foreach (var row in new[] { was.Row, near.Row }.Distinct())
        {
            double top = Math.Max(0, row * _layout.Row - _y - 1), bottom = Math.Min(_rows.ActualHeight, (row + 1) * _layout.Row - _y + 1);
            if (was.Row != near.Row && row >= 0 && bottom > top) _rows.Invalidate(new Rect(0, top, _rows.ActualWidth, bottom - top));
        }
    }

    private static void Place(Border clear, Rect box)
    {
        Canvas.SetLeft(clear, box.X);
        Canvas.SetTop(clear, box.Y);
        (clear.Width, clear.Height, clear.Visibility) = (box.Width, box.Height, Visibility.Visible);
    }

    private void Set(GridSpot? spot)
    {
        (_spot, _near) = (spot, _near with { Taken = -1 });
        Draw();
    }

    /// <summary>The keys come to a cell, or where there is none to a name, and that says where they are.</summary>
    protected override void OnGotFocus(RoutedEventArgs e)
    {
        // Only by Tab: a press says itself what it means.
        if (!Down(VirtualKey.Tab) || _spot != null || _near.Taken >= 0 || _says.Columns.Count == 0) return;
        if (_says.Count > 0) Choose(new(Math.Min((int)Math.Ceiling(_y / _layout.Row), _says.Count - 1), 0)); else if (Card != null) Take(0);
    }

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        var now = e.GetCurrentPoint(this);
        // A finger moves the rows.
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Touch || !now.Properties.IsLeftButtonPressed) return;
        Focus(FocusState.Pointer);
        e.Handled = true;
        // It may be the first that is heard of the pointer.
        _over = now.Position;
        Hover();
        var hit = Hit(now.Position);
        switch (hit.Part)
        {
            case GridPart.Edge: _drag = (hit.Col, _layout.Right(hit.Col, _x) - now.Position.X); break;
            case GridPart.Name: _meant = _near.Name; return;
            case GridPart.Opener: Opens?.Invoke(hit.Row); return;
            case GridPart.Nothing: Set(null); return;
            case GridPart.Cell when e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift) && _spot is { } first: Set(first with { To = hit.Row }); break;
            default: Set(new(hit.Row, hit.Col)); break;
        }
        _marks = hit.Part == GridPart.Cell;
        CapturePointer(e.Pointer);
    }

    protected override void OnPointerMoved(PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Touch) return;
        var at = e.GetCurrentPoint(this).Position;
        _over = at;
        if (_drag is var (col, off)) Widen(col, at.X + off - (col == 0 ? GridLayout.Gutter : _layout.Left(col, _x)));
        else if (_marks) { Mark(); if (at.Y < _layout.Head || at.Y > ActualHeight) _further.Start(); }
        else Hover();
    }

    /// <summary>The rows from where it was pressed to the pointer.</summary>
    private void Mark()
    {
        if (_spot is not { } spot || _over is not { } at) return;
        var row = Math.Clamp((int)Math.Floor((Math.Clamp(at.Y - _layout.Head, 0, Seen - 1) + _y) / _layout.Row), 0, _says.Count - 1);
        var next = spot with { To = row == spot.Row && !spot.Whole ? null : row };
        if (next != spot) Set(next);
    }

    /// <summary>Held above the first row in the window or below the last one, it goes on in that way.</summary>
    private void Further()
    {
        var past = _over is not { } at ? 0 : at.Y < _layout.Head ? at.Y - _layout.Head : Math.Max(0, at.Y - ActualHeight);
        if (!_marks || past == 0) { _further.Stop(); return; }
        To(_x, _y + past / 2);
        Mark();
    }

    protected override void OnPointerReleased(PointerRoutedEventArgs e)
    {
        var name = _meant;
        (_meant, _over) = (-1, e.GetCurrentPoint(this).Position);
        if (_marks) Mark();
        ReleasePointerCapture(e.Pointer);
        Hover();
        if (name >= 0 && name == _near.Name) Press(name);
    }

    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e)
    {
        if (_drag != null) Widened?.Invoke();
        (_drag, _marks) = (null, false);
        _further.Stop();
        Hover();
    }

    protected override void OnPointerExited(PointerRoutedEventArgs e)
    {
        if (_marks || _drag != null) return;
        _over = null;
        Hover();
    }

    /// <summary>A finger that moves nothing means what is under it.</summary>
    protected override void OnTapped(TappedRoutedEventArgs e)
    {
        if (e.PointerDeviceType != PointerDeviceType.Touch) return;
        var hit = Hit(e.GetPosition(this));
        if (hit.Part == GridPart.Opener) Opens?.Invoke(hit.Row);
        else if (hit.Part == GridPart.Cell) { Focus(FocusState.Pointer); Set(new(hit.Row, hit.Col)); }
        else if (hit.Part == GridPart.Name && Capsule(hit.Col).Contains(e.GetPosition(this))) Press(hit.Col);
    }

    protected override void OnDoubleTapped(DoubleTappedRoutedEventArgs e)
    {
        var hit = Hit(e.GetPosition(this));
        if (hit.Part == GridPart.Cell) Opens?.Invoke(hit.Row);
        if (hit.Part != GridPart.Edge) return;
        // As wide as its longest value. The second press took hold of the edge, and would pull it back.
        _drag = null;
        Widen(hit.Col, _natural[hit.Col]);
        Widened?.Invoke();
    }

    private void Widen(int col, double width)
    {
        Own[_says.Columns[col].Name] = Math.Round(Math.Clamp(width, GridLayout.Least, GridLayout.Most));
        Lay();
    }

    /// <summary>What a name opens, under it.</summary>
    internal void Press(int col)
    {
        if (Card == null || col >= _says.Columns.Count) return;
        if (col > 0) Reveal((int)Math.Ceiling(_y / _layout.Row), col);
        var card = Card(col);
        card.Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft;
        _near = _near with { Open = col };
        card.Closed += (_, _) => { _near = _near with { Open = -1 }; Draw(); };
        Draw();
        var box = Capsule(col);
        card.ShowAt(this, new FlyoutShowOptions { Position = new(box.X, box.Bottom + 2) });
    }

    private void Ask(UIElement sender, ContextRequestedEventArgs e)
    {
        var byHand = e.TryGetPosition(this, out var at);
        var spot = _spot;
        if (byHand)
        {
            var hit = Hit(at);
            if (hit.Part is not (GridPart.Cell or GridPart.Opener)) return;
            // What is marked is meant where it is one of these rows.
            if (spot?.Holds(hit.Row) != true) Set(spot = new(hit.Row, hit.Col));
        }
        if (spot is not { } chosen || Menu?.Invoke(chosen) is not { Items.Count: > 0 } menu) return;
        e.Handled = true;
        menu.ShowAt(this, new FlyoutShowOptions { Position = byHand ? at : new(Math.Max(_layout.Left(chosen.Col, _x), GridLayout.Gutter), Math.Clamp(_layout.Head + (chosen.Row + 1) * _layout.Row - _y, _layout.Head, ActualHeight)) });
    }

    // MARK: The keys

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        // With Alt they lead back and forward, and a step farther away.
        if (e.KeyStatus.IsMenuKeyDown || _says.Count == 0 && _near.Taken < 0 || _says.Columns.Count == 0) return;
        bool ctrl = Down(VirtualKey.Control), shift = Down(VirtualKey.Shift);
        e.Handled = _near.Taken >= 0 ? OnName(e.Key, ctrl) : OnRow(e.Key, ctrl, shift);
    }

    private static bool Down(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    private bool OnName(VirtualKey key, bool ctrl)
    {
        var (col, last) = (_near.Taken, _says.Columns.Count - 1);
        switch (key)
        {
            case VirtualKey.Right: Take(ctrl ? last : col + 1); return true;
            case VirtualKey.Left: Take(ctrl ? 0 : col - 1); return true;
            case VirtualKey.Home: Take(0); return true;
            case VirtualKey.End: Take(last); return true;
            case VirtualKey.Down: if (_says.Count > 0) Choose(new(0, col)); return true;
            case VirtualKey.Enter or VirtualKey.Space: Press(col); return true;
            default: return false;
        }
    }

    /// <summary>The keys go to a name.</summary>
    private void Take(int col)
    {
        col = Math.Clamp(col, 0, _says.Columns.Count - 1);
        Set(null);
        _near = _near with { Taken = col };
        To(_layout.Reveal(0, col, _x, _y, ActualWidth, Seen).X, _y);
        Draw();
    }

    private bool OnRow(VirtualKey key, bool ctrl, bool shift)
    {
        GridMove? move = key switch
        {
            VirtualKey.Down => ctrl ? GridMove.Bottom : GridMove.Down,
            VirtualKey.Up => ctrl ? GridMove.Top : GridMove.Up,
            VirtualKey.Right => ctrl ? GridMove.End : GridMove.Right,
            VirtualKey.Left => ctrl ? GridMove.Start : GridMove.Left,
            VirtualKey.Home => ctrl ? GridMove.Top : GridMove.Start,
            VirtualKey.End => ctrl ? GridMove.Bottom : GridMove.End,
            VirtualKey.PageDown => GridMove.PageDown,
            VirtualKey.PageUp => GridMove.PageUp,
            _ => null,
        };
        if (move is { } way)
        {
            // Above the first row are the names.
            if (way == GridMove.Up && !shift && _spot is { } at && (at.To ?? at.Row) == 0 && Card != null) { Take(at.Col); return true; }
            var next = GridHand.Move(_spot, way, shift, _says.Count, _says.Columns.Count, (int)Math.Ceiling(_y / _layout.Row), Math.Max(1, (int)(Seen / _layout.Row) - 1));
            Set(next);
            Reveal(next.To ?? next.Row, next.Col);
            return true;
        }
        switch (key)
        {
            case VirtualKey.C when ctrl: if (_spot is { } some) Copies?.Invoke(some); return true;
            case VirtualKey.A when ctrl: Set(new(0, _spot?.Col ?? 0, _says.Count - 1)); return true;
            case VirtualKey.Enter or VirtualKey.Space or VirtualKey.F2 when _spot is { } one && Opens != null: Opens(one.Row); return true;
            default: return false;
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GridPeer(this);

    /// <summary>The rows in the window, for who hears them. Where each is, in the grid.</summary>
    internal IEnumerable<(int Row, Rect Box)> InSight()
    {
        var (from, to) = _layout.Rows(_y, Seen + _layout.Head, _says.Count);
        for (var i = from; i < to; i++)
        {
            double top = Math.Max(_layout.Head, _layout.Head + i * _layout.Row - _y), bottom = Math.Min(ActualHeight, _layout.Head + (i + 1) * _layout.Row - _y);
            if (bottom > top) yield return (i, new(0, top, ActualWidth, bottom - top));
        }
    }

    internal IEnumerable<(int Col, Rect Box)> Heads() => _says.Columns.Select((_, i) => (i, Capsule(i)));
    internal string Spoken(int row) => GridText.Spoken(_says.Columns, _says.Row(row));
    internal string? Order(int col) => _says.Sort is var (sorted, desc) && sorted == col ? desc ? "Descending" : "Ascending" : null;
}
