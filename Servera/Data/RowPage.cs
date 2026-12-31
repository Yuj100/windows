using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Servera.Core;
using Servera.Core.Data;
using Servera.Look;
using Windows.System;
using Windows.UI.Core;

namespace Servera.Data;

/// <summary>Rows that can be read one by one.</summary>
/// <param name="Context">What they are of.</param>
/// <param name="Title">What one of them is called.</param>
/// <param name="Row">Null while it is on its way.</param>
/// <param name="Whole">The same with its long values whole, or null when they cannot be read.</param>
/// <param name="Moves">Another one is read now.</param>
internal sealed record RowsRead(string Context, IReadOnlyList<GridColumn> Columns, Func<int> Count, Func<int, string> Title, Func<int, GridRow?> Row, Func<int, Task<GridRow?>> Whole, Action<int> Moves, Action Close);

/// <summary>A row read whole: every value in full, one under the other. It lies over the grid it came from.</summary>
internal sealed partial class RowPage : UserControl
{
    private readonly RowsRead _of;
    private readonly TextBlock _title = Text.Say("", "subtitle", weight: FontWeights.SemiBold);
    private readonly Button _before, _next;
    private readonly ScrollViewer _way;
    private readonly Border _place = new() { MaxWidth = 880, VerticalAlignment = VerticalAlignment.Top };
    private readonly Grid _line;
    private int _at;
    /// <summary>What it shows now, and the same with nothing cut.</summary>
    private GridRow? _shown, _whole;
    private bool _wide = true;

    public RowPage(RowsRead of, int at)
    {
        (_of, _at) = (of, at);
        var back = Parts.Round(Icons.ChevronLeft, "Back");
        back.Click += (_, _) => _of.Close();
        AutomationProperties.SetHeadingLevel(_title, AutomationHeadingLevel.Level1);
        (_before, _next) = (Parts.Round(Icons.ChevronUp, "Previous Row"), Parts.Round(Icons.ChevronDown, "Next Row"));
        _before.Click += (_, _) => Go(-1);
        _next.Click += (_, _) => Go(1);
        var more = Parts.Round(Icons.Ellipsis, "More");
        more.Click += (_, _) =>
        {
            var menu = Parts.Menu();
            menu.Items.Add(Parts.Item("Copy as JSON", Copy));
            menu.ShowAt(more, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight });
        };
        var context = Text.Say(of.Context, "subtitle", "fg-muted");
        context.MaxWidth = 320;
        Grid.SetColumn(_title, 1);
        var names = new Grid { ColumnSpacing = 6, Margin = new(4, 0, 16, 0), ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) } }, Children = { context, _title } };
        var side = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _before, _next, more } };
        Grid.SetColumn(names, 1);
        Grid.SetColumn(side, 2);
        _line = new() { Height = 60, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } }, Children = { back, names, side } };
        // It stands in the middle however wide its values are.
        _way = new() { Content = new Grid { Children = { _place } }, IsTabStop = false, HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(_way, 1);
        Content = new Grid { Background = Inks.Of("bg"), RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = new(1, GridUnitType.Star) } }, Children = { _line, _way } };
        // The keys are on the page itself, and lead from row to row.
        (IsTabStop, UseSystemFocusVisuals) = (true, false);
        PreviewKeyDown += Key;
        Fit();
        Show();
    }

    public bool Wide { set { if (_wide != value) { _wide = value; Fit(); Lay(); } } }

    private void Fit() => (_line.Padding, _place.Margin) = (new(_wide ? 12 : 8, 0, _wide ? 20 : 12, 0), new(_wide ? 32 : 16, _wide ? 8 : 4, _wide ? 32 : 16, 96));

    private void Key(object sender, KeyRoutedEventArgs e)
    {
        if (e.KeyStatus.IsMenuKeyDown || Down(VirtualKey.Shift) || Down(VirtualKey.Control)) return;
        switch (e.Key)
        {
            case VirtualKey.Up: Go(-1); break;
            case VirtualKey.Down: Go(1); break;
            case VirtualKey.PageUp: _way.ChangeView(null, _way.VerticalOffset - _way.ViewportHeight + 40, null); break;
            case VirtualKey.PageDown: _way.ChangeView(null, _way.VerticalOffset + _way.ViewportHeight - 40, null); break;
            case VirtualKey.Home: _way.ChangeView(null, 0, null); break;
            case VirtualKey.End: _way.ChangeView(null, _way.ScrollableHeight, null); break;
            default: return;
        }
        e.Handled = true;

        static bool Down(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
    }

    private void Go(int by)
    {
        if (_at + by < 0 || _at + by >= _of.Count()) return;
        _at += by;
        (_shown, _whole) = (null, null);
        _of.Moves(_at);
        Show();
        _way.ChangeView(null, 0, null, disableAnimation: true);
        // A button that is at the end of its way gives the keys back.
        if (!_before.IsEnabled || !_next.IsEnabled) Focus(FocusState.Programmatic);
        FrameworkElementAutomationPeer.FromElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, _title.Text, "row");
    }

    /// <summary>Its rows are others now, or it has come.</summary>
    public void Show()
    {
        if (_at >= _of.Count()) { _of.Close(); return; }
        _title.Text = _of.Title(_at);
        this.Named($"{_of.Context} {_title.Text}");
        (_before.IsEnabled, _next.IsEnabled) = (_at > 0, _at < _of.Count() - 1);
        var row = _of.Row(_at);
        if (row != null && _shown != null && row.Cells.SequenceEqual(_shown.Cells)) return;
        (_shown, _whole) = (row, null);
        if (row?.Cut != null) _ = Read(row); else Lay();
    }

    private async Task Read(GridRow row)
    {
        var at = _at;
        _place.Child = null;
        var whole = _of.Whole(at);
        await Task.WhenAny(whole, Task.Delay(150));
        if (_shown != row) return;
        if (!whole.IsCompleted) _place.Child = Bones(_of.Columns.Count);
        var read = await whole;
        if (_shown != row) return;
        _whole = read;
        Lay();
    }

    private void Lay()
    {
        if ((_whole ?? _shown) is not { } row) { _place.Child = Bones(_of.Columns.Count); return; }
        _place.Child = new Pane(_of.Columns.Select((column, i) => Field(column, row.Cells.ElementAtOrDefault(i), row.IsCut(i))));
    }

    /// <summary>A name with its value beside it, or under it where there is no room.</summary>
    private Grid Field(GridColumn column, GridCell cell, bool cut)
    {
        var name = Text.Say("", on: Ground.Pane);
        name.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = column.Name, FontWeight = FontWeights.Medium });
        if (column.Type is { } type) name.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = $"  {type}", FontSize = DesignTokens.Type("caption"), Foreground = Inks.Of("fg-subtle", Ground.Pane) });
        ToolTipService.SetToolTip(name, string.Join(' ', new[] { column.Name, column.Type }.OfType<string>()));
        var value = ValueView.Of(cell, column.Kind, cut, Ground.Pane);
        (value.Margin, value.VerticalAlignment) = (new(0, _wide ? 8 : 0, 0, 6), VerticalAlignment.Top);
        var side = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Opacity = 0 };
        var bytes = cell.Text is { } hex && column.Kind == DataKind.Binary ? DataBytes.Of(hex, cut) : null;
        if (bytes != null && !cut) side.Children.Add(Sign(Icons.Download, "Download", () => Files.Save(this, column.Name, bytes.Says.Split(" · ")[0], $".{bytes.Ending}", "The file could not be written", path => File.WriteAllBytesAsync(path, DataBytes.Read(cell.Text!)))));
        else if (cell.Text is { Length: > 0 } text && !cut) side.Children.Add(Parts.Copy(text, "Copy", Ground.Pane));
        var row = new Grid { MinHeight = 52, Padding = new(20, 8, 12, 8), Background = Inks.Of("pane"), ColumnDefinitions = { new() { Width = _wide ? new(240) : new(1, GridUnitType.Star) }, new() { Width = _wide ? new(1, GridUnitType.Star) : GridLength.Auto }, new() { Width = GridLength.Auto } }, Children = { name, value, side } };
        if (_wide)
        {
            (name.VerticalAlignment, name.Margin) = (VerticalAlignment.Top, new(0, 7, 24, 0));
            Grid.SetColumn(value, 1);
            Grid.SetColumn(side, 2);
        }
        else
        {
            row.ColumnSpacing = 8;
            foreach (var _ in new[] { 0, 1 }) row.RowDefinitions.Add(new() { Height = GridLength.Auto });
            row.RowDefinitions[0].MinHeight = 32;
            Grid.SetRow(value, 1);
            Grid.SetColumnSpan(value, 2);
            Grid.SetColumn(side, 1);
        }
        row.CornerRadius = new(DesignTokens.Corner("card"));
        row.PointerEntered += (_, _) => side.Opacity = 1;
        row.PointerExited += (_, _) => side.Opacity = 0;
        side.GotFocus += (_, _) => side.Opacity = 1;
        side.LostFocus += (_, _) => side.Opacity = 0;
        AutomationProperties.SetName(row, column.Name);
        return row;
    }

    private static Button Sign(string icon, string name, Func<Task> act)
    {
        var button = Parts.Quiet(new Grid { Width = 32, Height = 32, Children = { Icons.Drawn(icon, 16, Inks.Of("fg-muted", Ground.Pane)) } }, name, name);
        (button.Background, button.MinHeight, button.VerticalAlignment) = (Inks.Of("surface-2", Ground.Pane), 32, VerticalAlignment.Center);
        button.Click += async (_, _) => await act();
        return button;
    }

    private static Pane Bones(int count) => new Pane(Enumerable.Range(0, Math.Clamp(count, 1, 12)).Select(i =>
    {
        var value = Parts.Bone(120 + 60 * (i * 7 % 5), Ground.Pane);
        Grid.SetColumn(value, 1);
        return new Grid { Height = 52, Padding = new(20, 0, 20, 0), ColumnDefinitions = { new() { Width = new(240) }, new() { Width = new(1, GridUnitType.Star) } }, Children = { Parts.Bone(64 + 24 * (i % 3), Ground.Pane), value } };
    })).Named("Loading");

    private void Copy()
    {
        if ((_whole ?? _shown) is { } row) Parts.Take(GridText.Json(_of.Columns, row));
    }
}
