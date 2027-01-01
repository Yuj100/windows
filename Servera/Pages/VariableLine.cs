using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Servera.Core;
using Servera.Core.Variables;
using Servera.Look;
using Windows.Devices.Input;
using Windows.Foundation;

namespace Servera.Pages;

/// <summary>A variable in one line: its name, its value or where that leads, and what waits for a deployment. A press shows its value.</summary>
internal sealed partial class VariableLine : UserControl
{
    /// <summary>A line of a value, and so many of them before someone wants to read it all.</summary>
    private const double Line = 20;
    private const int Lines = 4;
    private static readonly SolidColorBrush Clear = new(Microsoft.UI.Colors.Transparent);
    private readonly string _name;
    private readonly string? _wrong;
    private readonly Func<bool, ShownValue>? _value;
    private readonly Func<Reference, FrameworkElement?>? _mark;
    private readonly Func<Reference, ReferenceGap?>? _gap;
    private readonly Border _said = new() { IsHitTestVisible = false };
    private readonly FrameworkElement _called;
    private readonly TextBlock _note;
    private readonly Button? _button;
    private TextBlock? _plain;
    private bool? _open;
    private bool _whole;

    /// <param name="value">What stands where its value would, open or not; without one, nothing does.</param>
    /// <param name="wide">The value stands beside the name, and not under it.</param>
    /// <param name="mark">Whose variable a reference leads to, as a sign.</param>
    /// <param name="gap">What of a reference is not there.</param>
    /// <param name="copies">What its button copies.</param>
    /// <param name="open">Its value is shown; null when a press would show nothing else.</param>
    /// <param name="whole">However long it is.</param>
    /// <param name="turned">Someone opened it, or closed it again.</param>
    /// <param name="change">What was done to it since the last deployment.</param>
    /// <param name="wrong">What is wrong with it.</param>
    /// <param name="gone">It was deleted, and is still in what runs.</param>
    /// <param name="quiet">It is not one of the service's own.</param>
    /// <param name="shared">It is its project's.</param>
    /// <param name="secret">What is copied lets someone in, or may.</param>
    /// <param name="word">What stands there instead of a value.</param>
    public VariableLine(string name, Func<bool, ShownValue>? value, bool wide, Func<Reference, FrameworkElement?>? mark = null, Func<Reference, ReferenceGap?>? gap = null, string? copies = null,
        bool? open = null, bool whole = false, Action<bool>? turned = null, VariableChange? change = null, string? wrong = null, bool gone = false, bool quiet = false, bool shared = false, bool secret = true, string? word = null)
    {
        (_name, _value, _mark, _gap, _wrong, _open, _whole) = (name, value, mark, gap, wrong, open, whole);
        var all = new Grid { Background = Clear };
        if (open != null)
        {
            // The whole line is pressed, except what stands at its end.
            _button = new Button { Style = (Style)Application.Current.Resources["Row"], Background = Inks.Of("surface-2", Ground.Pane), VerticalAlignment = VerticalAlignment.Stretch };
            _button.Click += (_, _) => { Turn(); turned?.Invoke(_open == true); };
            all.Children.Add(_button);
        }
        _said.Child = word == null ? null : Word(word);
        var copy = copies == null ? null : Parts.Copy(copies, $"Copy {name}", Ground.Pane, secret);
        var ends = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        // In a narrow window the word about a deleted one stands where its value did.
        if (change != null && gone && !wide) (_said.Child, _said.IsHitTestVisible) = (Changed(change), true); else if (change != null) ends.Children.Add(Changed(change));
        if (copy != null && !wide) { copy.Margin = new(0, 0, -8, 0); ends.Children.Add(copy); }
        _called = Called(name, quiet, gone, shared);
        var columns = new VariableColumns(wide) { Children = { _called, _said, ends } };
        if (copy != null && wide) columns.Children.Add(copy);
        _note = Text.Say("", "caption", wrong == null ? "fg-muted" : "warning", on: Ground.Pane);
        (_note.TextWrapping, _note.Margin, _note.IsHitTestVisible) = (TextWrapping.Wrap, new(0, 4, 0, 8), false);
        all.Children.Add(new StackPanel { Padding = new(20, wide ? 8 : 10, 20, wide ? 8 : 10), Children = { columns, _note } });
        if (copies != null)
        {
            var menu = Parts.Menu();
            menu.Items.Add(Parts.Item("Copy Value", () => Parts.Take(copies, secret)));
            all.ContextFlyout = menu;
        }
        if (copy != null && wide) Nearby(all, copy);
        Content = all;
        IsTabStop = false;
        Lay();
    }

    private void Turn()
    {
        // A long one is first shown whole.
        if (_open == true && !_whole && _plain?.IsTextTrimmed == true) _whole = true; else (_open, _whole) = (_open != true, _open != true);
        Lay();
    }

    private void Lay()
    {
        var shown = _value?.Invoke(_open == true);
        _plain = null;
        if (shown != null) _said.Child = Value(shown);
        _note.Text = _wrong ?? shown?.Note ?? "";
        _note.Visibility = _note.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        if (_button == null) return;
        // The button says all of it.
        foreach (var part in new FrameworkElement[] { _called, _said, _note }) Unsaid(part);
        _button.Named($"{_name}: {VariableList.Spoken(shown!)}{(_note.Text == "" ? "" : $". {_note.Text}")}");
        ToolTipService.SetToolTip(_button, shown!.Hint);
    }

    private static void Unsaid(UIElement part)
    {
        AutomationProperties.SetAccessibilityView(part, AccessibilityView.Raw);
        if (part is Border { Child: { } child }) Unsaid(child);
        if (part is Panel all) foreach (var one in all.Children) Unsaid(one);
    }

    // ---- Its parts

    private static FrameworkElement Called(string name, bool quiet, bool gone, bool shared)
    {
        // It may go on in the next line after an underscore.
        var says = Code(name.Replace("_", "_\u200B"), gone ? "fg-subtle" : quiet ? "fg-muted" : "fg");
        if (!quiet && !gone) says.FontWeight = FontWeights.Medium;
        if (gone) says.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
        says.Named(shared ? $"{name}, shared by the project" : name);
        says.IsHitTestVisible = false;
        if (!shared) return says;
        var globe = new Border { Width = 16, Height = Line, VerticalAlignment = VerticalAlignment.Top, Background = Clear, Child = Icons.Drawn(Icons.Globe, 16, Inks.Of("fg-muted", Ground.Pane)) };
        ToolTipService.SetToolTip(globe, "Shared by the project");
        return new FlowRow(8) { Children = { says, globe } };
    }

    private FrameworkElement Value(ShownValue shown)
    {
        switch (shown.Look)
        {
            case ValueLook.Sealed: return Beside(Icons.Drawn(Icons.Lock, 16, Inks.Of("fg-muted", Ground.Pane)), Word("Sealed", "fg-muted"));
            case ValueLook.Empty: return From(Word("Empty"));
            case ValueLook.Hidden:
                var dots = Code("••••••••", "fg-subtle");
                dots.CharacterSpacing = 115;
                return dots;
            case ValueLook.Plain:
                var (text, parts) = Syntax.Breaking(shown.Text, Syntax.Value(shown.Text));
                _plain = Code(text, "fg-muted");
                _plain.TextHighlighters.Coloured(parts, Ground.Pane);
                _plain.MaxLines = _whole ? 0 : Lines;
                return From(_plain);
            default:
                // A step before a sign and before dots; what only separates stands close.
                var all = new FlowRow(before: part => part is FrameworkElement { Tag: double step } ? step : 0);
                foreach (var part in shown.Parts!)
                {
                    if (part.To is { } to) all.Children.Add(Path(to));
                    else
                    {
                        var says = Code(part.Text, "fg-subtle");
                        says.Tag = part.Text.StartsWith('•') ? 5.0 : 0.0;
                        all.Children.Add(says);
                    }
                }
                return all;
        }

        // The sign still says that it comes from elsewhere.
        FrameworkElement From(FrameworkElement value) => shown.From is { } from && _mark?.Invoke(from) is { } mark ? Beside(mark, value) : value;
    }

    /// <summary>Whose variable, and which. The part that is not there is amber.</summary>
    private FrameworkElement Path(Reference to)
    {
        var gap = _gap?.Invoke(to);
        var says = Code("", "fg");
        if (to.Scope != "") says.Inlines.Add(new Run { Text = $"{to.Scope}.\u200B", Foreground = Inks.Of(gap == ReferenceGap.Service ? "warning" : "fg-muted", Ground.Pane) });
        says.Inlines.Add(new Run { Text = to.Key.Replace("_", "_\u200B"), Foreground = Inks.Of(gap == null ? "fg" : "warning", Ground.Pane) });
        if (_mark?.Invoke(to) is not { } mark) return says;
        var all = Beside(mark, says);
        all.Tag = 5.0;
        return all;
    }

    private static Grid Beside(FrameworkElement mark, FrameworkElement value)
    {
        Grid.SetColumn(value, 1);
        return new() { ColumnSpacing = 6, HorizontalAlignment = HorizontalAlignment.Left, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) } }, Children = { new Grid { Height = Line, VerticalAlignment = VerticalAlignment.Top, Children = { mark } }, value } };
    }

    private static TextBlock Code(string text, string ink)
    {
        var says = Text.Say(text, "caption", ink, on: Ground.Pane);
        (says.FontFamily, says.LineHeight, says.LineStackingStrategy, says.TextWrapping, says.VerticalAlignment) = (Text.Code, Line, LineStackingStrategy.BlockLineHeight, TextWrapping.Wrap, VerticalAlignment.Top);
        return says;
    }

    private static TextBlock Word(string text, string ink = "fg-subtle")
    {
        var says = Text.Say(text, "caption", ink, on: Ground.Pane);
        (says.LineHeight, says.LineStackingStrategy) = (Line, LineStackingStrategy.BlockLineHeight);
        return says;
    }

    /// <summary>What was done to it; who and when, on resting there.</summary>
    private static TextBlock Changed(VariableChange change)
    {
        var says = Word(change.Word, "change");
        ToolTipService.SetToolTip(says, change.Hint(DateTimeOffset.Now));
        says.PointerEntered += (_, _) => ToolTipService.SetToolTip(says, change.Hint(DateTimeOffset.Now));
        return says;
    }

    /// <summary>What copies it shows while the pointer or the keys are on the line, and always where there is no pointer.</summary>
    private static void Nearby(Grid line, Button copy)
    {
        if (new MouseCapabilities().MousePresent == 0) return;
        var (near, keys) = (false, false);
        line.PointerEntered += (_, _) => Say(near = true, keys);
        line.PointerExited += (_, _) => Say(near = false, keys);
        copy.GotFocus += (_, _) => Say(near, keys = copy.FocusState == FocusState.Keyboard);
        copy.LostFocus += (_, _) => Say(near, keys = false);
        Say(false, false);

        void Say(bool over, bool on) => copy.Opacity = over || on ? 1 : 0;
    }
}

/// <summary>Where the parts of a line stand: a name, its value beside it, what waits at the end, and over the end of the value what copies it. In a narrow window the value is under the name.</summary>
internal sealed partial class VariableColumns(bool wide) : Panel
{
    private const double Gap = 20, Least = 36, Copies = 36;

    protected override Size MeasureOverride(Size available)
    {
        var any = new Size(available.Width, double.PositiveInfinity);
        Children[2].Measure(any);
        if (Children.Count > 3) Children[3].Measure(any);
        var (first, second) = Widths(available.Width);
        Children[0].Measure(new(first, double.PositiveInfinity));
        Children[1].Measure(new(second, double.PositiveInfinity));
        var (name, value) = (Children[0].DesiredSize.Height, Children[1].DesiredSize.Height);
        return new(available.Width, Math.Max(wide ? Math.Max(name, value) + 16 : name + value + 12, Math.Max(Least, Children[2].DesiredSize.Height)));
    }

    protected override Size ArrangeOverride(Size size)
    {
        var (first, second) = Widths(size.Width);
        var (name, end) = (Children[0].DesiredSize.Height, Children[2].DesiredSize);
        double over = wide ? 8 : 3, left = wide ? first + Gap : 0;
        Children[0].Arrange(new(0, over, first, name));
        Children[1].Arrange(new(left, wide ? over : name + 9, second, Children[1].DesiredSize.Height));
        Children[2].Arrange(new(size.Width - end.Width, wide ? (Least - end.Height) / 2 : (size.Height - end.Height) / 2, end.Width, end.Height));
        if (Children.Count > 3) Children[3].Arrange(new(left + second + Copies - Children[3].DesiredSize.Width, (Least - Children[3].DesiredSize.Height) / 2, Children[3].DesiredSize.Width, Children[3].DesiredSize.Height));
        return size;
    }

    private (double Name, double Value) Widths(double width)
    {
        var end = Children[2].DesiredSize.Width is > 0 and var some ? some + (wide ? Gap : 12) : 0;
        if (!wide) return (Math.Max(0, width - end), Math.Max(0, width - end));
        var first = Math.Floor(width * 0.4);
        return (first, Math.Max(0, width - first - Gap - end - (Children.Count > 3 ? Copies : 0)));
    }
}
