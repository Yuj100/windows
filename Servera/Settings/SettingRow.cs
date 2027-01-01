using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Shapes;
using Servera.Core;
using Servera.Core.Map;
using Servera.Core.Settings;
using Servera.Look;
using Servera.Map;
using Windows.Foundation;

namespace Servera.Settings;

/// <summary>A row an address can lead to.</summary>
internal abstract partial class PlacedRow : UserControl
{
    private readonly Grid _room = new();

    protected PlacedRow() => Content = _room;

    protected void Put(FrameworkElement shown) => _room.Children.Add(shown);

    /// <summary>It is lit for a moment: someone was led here.</summary>
    public async void Light()
    {
        var light = new Rectangle { Fill = Inks.Of("surface-2", Ground.Pane), Opacity = 0 };
        _room.Children.Insert(0, light);
        await Motion.To(light, "Opacity", 1, "panel");
        await Task.Delay(1400);
        await Motion.To(light, "Opacity", 0, "panel");
        _room.Children.Remove(light);
    }
}

/// <summary>One setting: its name, and at its end what it is set to. What is saved and not deployed yet has a blue dot.</summary>
internal sealed partial class SettingRow : PlacedRow
{
    /// <summary>A value of more letters than this is there whole, in a column of its own.</summary>
    private const int Short = 18;
    private const double Column = 320, Highest = 380;
    private readonly SettingLine _line;
    private readonly bool _wide;
    private readonly Ground _on;
    private readonly CardMark? _mark;

    /// <param name="open">What a press leads to.</param>
    /// <param name="again">Reads what could not be read.</param>
    /// <param name="mark">The sign before its value.</param>
    public SettingRow(SettingLine line, bool wide, Action? open = null, Action? again = null, CardMark? mark = null, Ground on = Ground.Pane)
    {
        (_line, _wide, _on, _mark) = (line, wide, on, mark);
        var stacks = line.Typed && line.Value is { } value && (value.Length > Short || value.Contains('\n'));
        FrameworkElement shown = stacks ? Stacked() : Lined(open != null, again);
        if (open != null)
        {
            var button = new Button { Style = (Style)Application.Current.Resources["Row"], Background = Inks.Of("surface-2", on), Content = shown }
                .Named(string.Join(", ", new[] { line.Title, line.Waits, line.Note, line.Value }.Where(one => one is not (null or ""))));
            button.Click += (_, _) => open();
            shown = button;
        }
        if (line.Share is { } share) shown = new StackPanel { Children = { shown, Reached(share) } };
        Put(shown);
    }

    /// <summary>Its name, with what is said under it.</summary>
    /// <param name="under">An address there is no room for beside it.</param>
    private StackPanel Naming(string? under = null)
    {
        var title = Text.Say(_line.Title, ink: _line.Quiet ? "fg-muted" : "fg", weight: _line.Quiet ? FontWeights.Normal : FontWeights.Medium, on: _on);
        FrameworkElement first = title;
        if (_line.Waits is { } waits)
        {
            var dot = new Ellipse { Width = 8, Height = 8, Fill = Inks.Of("change", _on), VerticalAlignment = VerticalAlignment.Center };
            ToolTipService.SetToolTip(dot, waits);
            title.Named($"{_line.Title}, {waits}");
            first = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { title, dot } };
        }
        else title.TextWrapping = TextWrapping.Wrap;
        if (_line.Hint is { } hint)
        {
            ToolTipService.SetToolTip(title, hint);
            AutomationProperties.SetHelpText(title, hint);
        }
        var all = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { first } };
        if (under != null) all.Children.Add(Wrapped(Code(Text.Say(under.Breaking(), "caption", "fg-muted", on: _on)).Named(under)));
        if (_line.Note is { } note)
        {
            var says = Wrapped(Text.Say(note, "caption", _line.Ink, on: _on));
            all.Children.Add(_line.NoteIsCode ? Code(says) : says);
        }
        return all;
    }

    private FrameworkElement Lined(bool opens, Action? again)
    {
        // An address stands whole under its name where there is no room beside it.
        var under = !_wide && _line.IsCode && _line.Copies is var (whole, _) && _line.Value == whole;
        var end = new Grid { ColumnSpacing = 8 };
        if (_mark is { } mark) Add(Marks.Shown(mark, 18, _on));
        if (_line.Coming) Add(Parts.Bone(96, _on));
        else if (_line.Busy) Add(Parts.Dot(Tone.Warning, busy: true).Named(_line.Value ?? "Under way"));
        if (!under && _line.Value is { Length: > 0 }) Add(Value(), takes: true);
        if (_line.Copies is var (text, name))
        {
            var copy = Parts.Copy(text, name, _on);
            copy.Margin = new(0, 0, -8, 0);
            Add(copy);
        }
        if (_line.Unread && again != null)
        {
            var button = Parts.Pill("Try Again", on: _on);
            button.Click += (_, _) => again();
            Add(button);
        }
        if (opens)
        {
            var arrow = Icons.Drawn(Icons.ChevronRight, 16, Inks.Of("fg-subtle", _on));
            arrow.Margin = new(8, 0, -4, 0);
            Add(arrow);
        }
        var line = new Sides(16) { MinHeight = Row.Tall - 20, Children = { Naming(under ? _line.Value : null), end } };
        return new Border { Padding = new(20, 10, 20, 10), Child = line };

        void Add(FrameworkElement part, bool takes = false)
        {
            Grid.SetColumn(part, end.ColumnDefinitions.Count);
            end.ColumnDefinitions.Add(new() { Width = takes ? new(1, GridUnitType.Star) : GridLength.Auto });
            part.VerticalAlignment = VerticalAlignment.Center;
            end.Children.Add(part);
        }
    }

    private TextBlock Value()
    {
        var says = Text.Say("", ink: "fg-muted", on: _on);
        says.Inlines.Clear();
        var value = new Run { Text = _line.Value };
        if (_line.IsCode) (value.FontFamily, value.FontSize) = (Text.Code, DesignTokens.Type("caption"));
        says.Inlines.Add(value);
        if (_line.Aside is { } aside) says.Inlines.Add(new Run { Text = aside });
        // With digits of one width a hyphen gets that width too.
        if (!_line.IsCode && !_line.Value!.Contains('-')) says.Digits();
        says.TextHighlighters.Coloured(Syntax.Of(_line.Language, _line.Value!), _on);
        says.IsTextTrimmedChanged += (_, _) => ToolTipService.SetToolTip(says, says.IsTextTrimmed ? _line.Value + _line.Aside : null);
        return says;
    }

    /// <summary>What someone typed, whole: beside its name, or under it where there is little room.</summary>
    private FrameworkElement Stacked()
    {
        var lines = _line.HasLines || _line.Value!.Contains('\n');
        var says = Value();
        (says.TextWrapping, says.TextTrimming, says.IsTextSelectionEnabled, says.VerticalAlignment) = (TextWrapping.Wrap, TextTrimming.None, true, VerticalAlignment.Center);
        says.TextAlignment = _wide && !lines ? TextAlignment.Right : TextAlignment.Left;
        FrameworkElement value = !lines ? says : new ScrollViewer { Content = says, MaxHeight = Highest, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollMode = ScrollMode.Disabled };
        if (_mark is { } mark)
        {
            var sign = Marks.Shown(mark, 18, _on);
            sign.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(value, 1);
            value = new Grid
            {
                ColumnSpacing = 8,
                HorizontalAlignment = _wide ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto } },
                Children = { sign, value },
            };
            says.MaxWidth = Column - 26;
        }
        if (!_wide) return new StackPanel { Spacing = 8, Padding = new(20, 12, 20, 14), Children = { Naming(), value } };
        // One line stands in the middle of its row, and several keep off its edges.
        value = new Border { MinHeight = 40, Padding = new(0, 6, 0, 6), Child = value };
        var name = Naming();
        // It stands beside the first line.
        var first = new Grid { MinHeight = 40, VerticalAlignment = VerticalAlignment.Top, Children = { name } };
        Grid.SetColumn(value, 1);
        return new Grid
        {
            MinHeight = Row.Tall,
            Padding = new(20, 6, 20, 6),
            ColumnSpacing = 16,
            ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = new(Column) } },
            Children = { first, value },
        };
    }

    /// <summary>How far something under way is.</summary>
    private Grid Reached(double share)
    {
        var (way, done) = (new Border { Background = Inks.Of("surface-3", _on), CornerRadius = new(2) }, new Border { Background = Inks.Of("fg", _on), CornerRadius = new(2) });
        Grid.SetColumnSpan(way, 2);
        return new Grid
        {
            Height = 4,
            Margin = new(20, 0, 20, 14),
            ColumnDefinitions = { new() { Width = new(share, GridUnitType.Star) }, new() { Width = new(1 - share, GridUnitType.Star) } },
            Children = { way, done },
        }.Named($"{Format.Percent(share * 100)} copied");
    }

    private static TextBlock Wrapped(TextBlock text)
    {
        text.TextWrapping = TextWrapping.Wrap;
        return text;
    }

    private static TextBlock Code(TextBlock text)
    {
        text.FontFamily = Text.Code;
        return text;
    }
}

/// <summary>Two things at the two ends of a line. Where both have no room the second gives way, but never to less than half of it.</summary>
internal sealed partial class Sides(double gap) : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        var (first, second) = (Children[0], Children[1]);
        first.Measure(new(double.PositiveInfinity, available.Height));
        second.Measure(new(double.PositiveInfinity, available.Height));
        // With nothing at the end the whole line is the first one's.
        var between = second.DesiredSize.Width > 0 ? gap : 0;
        var free = Math.Max(0, available.Width - between);
        if (first.DesiredSize.Width + second.DesiredSize.Width > free)
        {
            // Asked for exactly the width it has, a text may still be cut.
            if (Math.Max(free - first.DesiredSize.Width, free / 2) is var most && second.DesiredSize.Width > most) second.Measure(new(most, available.Height));
            first.Measure(new(Math.Max(0, free - second.DesiredSize.Width), available.Height));
        }
        return new(double.IsInfinity(available.Width) ? first.DesiredSize.Width + between + second.DesiredSize.Width : available.Width, Math.Max(first.DesiredSize.Height, second.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var wide = Children[1].DesiredSize.Width;
        Children[0].Arrange(new(0, 0, Math.Max(0, size.Width - wide - (wide > 0 ? gap : 0)), size.Height));
        Children[1].Arrange(new(Math.Max(0, size.Width - wide), 0, wide, size.Height));
        return size;
    }
}
