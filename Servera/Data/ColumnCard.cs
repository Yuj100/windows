using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Servera.Core;
using Servera.Core.Data;
using Servera.Look;
using Windows.System;

namespace Servera.Data;

/// <summary>What the name of a column opens: what it is, its order, and the rows to look for in it.</summary>
internal static class ColumnCard
{
    public const double Width = 272;

    /// <param name="facts">"bigint, not null, primary key".</param>
    /// <param name="sort">The order the rows have, by whatever column.</param>
    public static Flyout Of(GridColumn column, string facts, IReadOnlyList<string>? choices, DataSort? sort, Action<DataSort?> order, Action<DataFilter> filter)
    {
        var all = new StackPanel { Width = Width - 2, Padding = new(8, 8, 8, 14) };
        var card = Parts.Over(all, Width);
        if (facts != "")
        {
            var says = Text.Say(facts, "caption", "fg-subtle", on: Ground.Over);
            (says.TextWrapping, says.Margin, says.IsTextSelectionEnabled) = (TextWrapping.Wrap, new(10, 6, 10, 6), true);
            all.Children.Add(says);
        }
        foreach (var desc in new[] { false, true })
        {
            var on = sort == new DataSort(column.Name, desc);
            // The one in use, pressed again, gives the first order back.
            all.Children.Add(Item(desc ? Icons.ArrowDown : Icons.ArrowUp, desc ? "Sort Descending" : "Sort Ascending", on, () => { card.Hide(); order(on ? null : new(column.Name, desc)); }));
        }
        var line = Parts.Hairline(Ground.Over);
        line.Margin = new(10, 8, 10, 14);
        all.Children.Add(line);
        all.Children.Add(new FilterForm(column.Name, column.Kind, choices, null, next => { card.Hide(); filter(next); }) { Margin = new(6, 0, 6, 0) });
        return card;
    }

    private static Button Item(string icon, string name, bool on, Action act)
    {
        var says = Text.Say(name, on: Ground.Over);
        Grid.SetColumn(says, 1);
        var line = new Grid { MinHeight = 36, Padding = new(10, 0, 10, 0), ColumnSpacing = 10, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } }, Children = { Icons.Drawn(icon, 16, Inks.Of("fg-muted", Ground.Over)), says } };
        if (on)
        {
            var check = Icons.Drawn(Icons.Check, 16, Inks.Of("fg-muted", Ground.Over));
            Grid.SetColumn(check, 2);
            line.Children.Add(check);
        }
        var button = Parts.Quiet(line, on ? $"{name}, on" : name);
        (button.Background, button.CornerRadius) = (Inks.Of("surface-2", Ground.Over), new(DesignTokens.Corner("control")));
        (button.HorizontalAlignment, button.HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
        button.Click += (_, _) => act();
        return button;
    }
}

/// <summary>One condition: what to compare, and with what.</summary>
internal sealed partial class FilterForm : UserControl
{
    private readonly string _column;
    private readonly IReadOnlyList<string>? _choices;
    private readonly Action<DataFilter> _done;
    private readonly TextBox _value;
    private readonly Border _what = new();
    private string _op, _choice;

    /// <param name="choices">There are only these values.</param>
    /// <param name="start">It is changed.</param>
    public FilterForm(string column, DataKind kind, IReadOnlyList<string>? choices, DataFilter? start, Action<DataFilter> done)
    {
        (_column, _choices, _done) = (column, choices is { Count: > 0 } ? choices : null, done);
        var ops = DataFilter.Conditions(_choices == null ? kind : DataKind.Choice);
        (_op, _choice) = (start?.Op ?? ops[0], start?.Value ?? _choices?[0] ?? "");
        _value = Parts.Field(kind == DataKind.Time ? "2026-12-01" : "Value", Ground.Over).Named("Value");
        (_value.Text, _value.IsSpellCheckEnabled) = (_choices == null ? _choice : "", false);
        _value.KeyDown += (_, e) => { if (e.Key == VirtualKey.Enter) { e.Handled = true; Send(); } };
        var send = Parts.Pill("Filter", on: Ground.Over);
        (send.HorizontalAlignment, send.HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
        ((StackPanel)((Border)send.Content).Child).HorizontalAlignment = HorizontalAlignment.Center;
        send.Click += (_, _) => Send();
        Content = new StackPanel { Spacing = 8, Children = { Picker("Condition", ops, _op, op => DataFilter.Word(op, kind), op => { _op = op; Lay(); if (_choices == null) _value.Focus(FocusState.Programmatic); }), _what, send } };
        IsTabStop = false;
        // The keys are where something is to be written.
        _value.Loaded += (_, _) => { _value.Focus(FocusState.Programmatic); _value.SelectAll(); };
        Lay();
    }

    private void Lay()
    {
        _what.Visibility = DataFilter.Needs(_op) ? Visibility.Visible : Visibility.Collapsed;
        if (_what.Child == null) _what.Child = _choices == null ? _value : Picker("Value", _choices, _choice, one => one == "" ? "empty" : one, one => _choice = one);
    }

    private void Send() => _done(new(_column, _op, DataFilter.Needs(_op) ? _choices == null ? _value.Text : _choice : null));

    /// <summary>One of a few, chosen from a menu.</summary>
    private static Button Picker(string name, IReadOnlyList<string> all, string chosen, Func<string, string> word, Action<string> pick)
    {
        var says = Text.Say(word(chosen), on: Ground.Over);
        var chevron = Icons.Drawn(Icons.ChevronDown, 16, Inks.Of("fg-muted", Ground.Over));
        Grid.SetColumn(chevron, 1);
        var button = Parts.Quiet(new Grid { MinHeight = 40, Padding = new(14, 0, 12, 0), ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } }, Children = { says, chevron }, Background = Inks.Of("field", Ground.Over), CornerRadius = new(DesignTokens.Corner("control")) }, $"{name}, {word(chosen)}");
        (button.Padding, button.CornerRadius) = (new(0), new(DesignTokens.Corner("control")));
        (button.HorizontalAlignment, button.HorizontalContentAlignment) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch);
        button.Click += (_, _) =>
        {
            var menu = Parts.Menu();
            foreach (var one in all) menu.Items.Add(Parts.Check(word(one), one == chosen, () => { (chosen, says.Text) = (one, word(one)); button.Named($"{name}, {word(one)}"); pick(one); }));
            menu.ShowAt(button);
        };
        return button;
    }
}

/// <summary>The conditions the rows were chosen by: each can be changed, or taken away.</summary>
internal sealed partial class FilterTokens : UserControl
{
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Spacing = 6 };

    public FilterTokens()
    {
        Content = new ScrollViewer { Content = _row, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, IsTabStop = false };
        (IsTabStop, VerticalAlignment) = (false, VerticalAlignment.Center);
    }

    public void Say(IReadOnlyList<DataFilter> filters, Func<string, (DataKind Kind, IReadOnlyList<string>? Choices)> column, Action<IReadOnlyList<DataFilter>> filter)
    {
        _row.Children.Clear();
        Visibility = filters.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var one in filters) _row.Children.Add(Token(one));

        Border Token(DataFilter one)
        {
            var (kind, choices) = column(one.Column);
            var words = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Height = 36, Margin = new(14, 0, 4, 0), Children = { Text.Say(one.Column, "caption", weight: FontWeights.Medium), Text.Say(DataFilter.Word(one.Op, kind), "caption", "fg-muted") } };
            if (DataFilter.Needs(one.Op))
            {
                var value = Text.Say(one.Value is null or "" ? "\"\"" : one.Value, "caption");
                (value.FontFamily, value.MaxWidth) = (Text.Code, 160);
                words.Children.Add(value);
            }
            var change = new Button { Content = words, CornerRadius = new(18) }.Bare().Named($"Change: {one.Says(kind)}");
            change.Click += (_, _) =>
            {
                Flyout? card = null;
                card = Parts.Over(new Border { Width = ColumnCard.Width - 2, Padding = new(14), Child = new FilterForm(one.Column, kind, choices, one, next => { card!.Hide(); filter(filters.With(next, one)); }) }, ColumnCard.Width);
                card.ShowAt(change, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
            };
            var away = Parts.Quiet(new Grid { Width = 28, Height = 28, Children = { Icons.Drawn(Icons.X, 14, Inks.Of("fg-muted")) } }, $"Remove: {one.Says(kind)}", "Remove");
            (away.Background, away.MinHeight, away.Margin, away.VerticalAlignment) = (Inks.Of("surface-3"), 28, new(0, 0, 4, 0), VerticalAlignment.Center);
            away.Click += (_, _) => filter(filters.Where(other => other != one).ToArray());
            return new() { CornerRadius = new(18), Background = Inks.Of("surface-2"), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { change, away } } };
        }
    }
}
