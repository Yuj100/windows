using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Servera.Core;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;
using Canvas = Microsoft.UI.Xaml.Controls.Canvas;

namespace Servera.Look;

/// <summary>
/// A file to read: its lines with their numbers, in the colours of its language. A long line runs on out of sight, and the
/// numbers stay where they are.
/// </summary>
internal sealed partial class CodeView : UserControl
{
    /// <summary>The numbers' column at least, and what lies between them and the lines. The lines go on by so much at most.</summary>
    private const double Least = 40, Gap = 16, Row = 21, Above = 4, Most = 60;
    /// <summary>What was found has this ground.</summary>
    private static readonly SolidColorBrush Yellow = new(Windows.UI.Color.FromArgb(255, 255, 204, 0));
    /// <summary>What the text begins with, before its first letter: a paragraph and a run.</summary>
    private const int Lead = 2;
    /// <summary>
    /// So many lines are painted as one, or a long file would fill the memory. Each page is laid out from the first line on:
    /// so much work is that in all, and of a very long file there are fewer and larger ones.
    /// </summary>
    private const int Page = 100, Work = 1_200_000;
    private readonly TextBlock _numbers = Text.Say("", "caption", "fg-subtle");
    private readonly RichTextBlock _text = new() { FontFamily = Text.Code, FontSize = DesignTokens.Type("caption"), Foreground = Inks.Of("fg"), LineHeight = Row, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextWrapping = TextWrapping.NoWrap, UseLayoutRounding = false };
    private readonly Run _run = new();
    /// <summary>
    /// The text runs from one page on to the next, and is marked as one. Were each rounded to whole pixels, the lines would
    /// move away from their numbers bit by bit.
    /// </summary>
    private readonly StackPanel _pages = new() { Margin = new(0, Above, 24, 80), UseLayoutRounding = false };
    private readonly Border _gutter;
    private readonly Grid _all;
    private readonly ScrollViewer _way;
    /// <summary>What was found, under the letters: only what is in view is there.</summary>
    private readonly Canvas _marks = new() { IsHitTestVisible = false };
    private string? _path;
    private CodeText _shown = new("");
    private string _word = "";
    private IReadOnlyList<int> _found = Array.Empty<int>();
    private int _current;
    private int _page = Page;
    /// <summary>The pages that are painted, and the lines whose numbers are.</summary>
    private (int First, int Last) _near = (0, -1), _numbered = (0, -1);
    /// <summary>While it is marked past the edge, the lines go on.</summary>
    private readonly DispatcherTimer _further = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private Point _hand;
    /// <summary>The letter that was pressed.</summary>
    private int _from;

    public CodeView()
    {
        (_numbers.FontFamily, _numbers.LineHeight, _numbers.LineStackingStrategy, _numbers.TextAlignment, _numbers.VerticalAlignment) = (Text.Code, Row, LineStackingStrategy.BlockLineHeight, TextAlignment.Right, VerticalAlignment.Top);
        AutomationProperties.SetAccessibilityView(_numbers, AccessibilityView.Raw);
        _text.Blocks.Add(new Paragraph { Inlines = { _run } });
        _pages.Children.Add(_text);
        // It begins a little before the edge: moved to the side, it can stand between two pixels.
        _gutter = new() { Margin = new(-2, 0, 0, 0), Padding = new(2, 0, 0, 0), Background = Inks.Of("bg"), Child = _numbers };
        Canvas.SetZIndex(_gutter, 1);
        _all = new() { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) } }, Children = { _gutter, _marks, _pages } };
        Grid.SetColumn(_marks, 1);
        Grid.SetColumn(_pages, 1);
        Content = _way = new() { Content = _all, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsTabStop = false };
        ElementCompositionPreview.SetIsTranslationEnabled(_gutter, true);
        Loaded += (_, _) => Pin();
        _text.Loaded += (_, _) => Take();
        _text.SelectionChanged += (_, _) => Paint();
        // Windows' own would copy what is shown, with the breaks in a line that is too long.
        (_text.ContextFlyout, _text.SelectionFlyout) = (null, null);
        _pages.ContextRequested += Ask;
        // The text keeps these to itself.
        _pages.AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) => { if (!Down(VirtualKey.Shift)) _from = Under(e.GetCurrentPoint(_way).Position); }), true);
        _pages.AddHandler(PointerMovedEvent, new PointerEventHandler(Moved), true);
        foreach (var end in new[] { PointerReleasedEvent, PointerCaptureLostEvent }) _pages.AddHandler(end, new PointerEventHandler((_, _) => _further.Stop()), true);
        _further.Tick += (_, _) => Further();
        Unloaded += (_, _) => _further.Stop();
        _text.PreviewKeyDown += (_, e) => e.Handled = e.Key is VirtualKey.C or VirtualKey.Insert && Down(VirtualKey.Control) && Copy();
        _way.ViewChanged += (_, _) => Near();
        _way.SizeChanged += (_, _) => Near();
    }

    /// <summary>It moves up and down with the lines, and not to the side.</summary>
    private void Pin()
    {
        var way = ElementCompositionPreview.GetScrollViewerManipulationPropertySet(_way);
        var stays = way.Compositor.CreateExpressionAnimation("-way.Translation.X");
        stays.SetReferenceParameter("way", way);
        ElementCompositionPreview.GetElementVisual(_gutter).StartAnimation("Translation.X", stays);
    }

    /// <summary>The same file is shown where it was, with what is new in it.</summary>
    public void Show(string path, string text)
    {
        var other = path != _path;
        var code = new CodeText(text);
        if (!other && code.Text == _shown.Text) return;
        (_path, _shown) = (path, code);
        // The column is as wide as the last number.
        (_numbers.Text, _near, _numbered, _page) = ($"{code.Lines}", (0, -1), (0, -1), Page * (1 + (int)((long)code.Lines * code.Lines / Work / Page)));
        _gutter.MinWidth = 0;
        _gutter.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        _gutter.MinWidth = Math.Max(Least, _gutter.DesiredSize.Width) + 2;
        Cut();
        _run.Text = code.Text;
        _text.Named(path);
        _text.TextHighlighters.Coloured(code.Shown(Syntax.File(path, code.Whole)));
        UpdateLayout();
        if (other) _way.ChangeView(0, 0, null, disableAnimation: true);
        Near();
        Look(from: other || _found.Count == 0 ? 0 : _found[_current]);
    }

    private void Cut()
    {
        var (all, count) = (_pages.Children, (_shown.Lines - 1) / _page + 1);
        while (all.Count > count) all.RemoveAt(all.Count - 1);
        while (all.Count < count) all.Add(new RichTextBlockOverflow { UseLayoutRounding = false });
        for (var i = 0; i < count; i++)
        {
            var next = i + 1 < count ? (RichTextBlockOverflow)all[i + 1] : null;
            if (all[i] is RichTextBlockOverflow over) over.OverflowContentTarget = next; else _text.OverflowContentTarget = next;
            ((FrameworkElement)all[i]).Height = Math.Min(_page, _shown.Lines - i * _page) * Row;
        }
    }

    /// <summary>The pages in view are painted, and the one before and after them.</summary>
    private void Near()
    {
        var first = (int)(Math.Max(0, _way.VerticalOffset - Room) / Row);
        var last = Math.Min(_shown.Lines - 1, first + (int)(_way.ViewportHeight / Row) + 1);
        var near = (First: Math.Max(0, first / _page - 1), Last: Math.Min(_pages.Children.Count - 1, last / _page + 1));
        if (near != _near)
        {
            _near = near;
            for (var i = 0; i < _pages.Children.Count; i++) _pages.Children[i].Opacity = i >= near.First && i <= near.Last ? 1 : 0;
        }
        if (first < _numbered.First || last > _numbered.Last)
        {
            _numbered = (Math.Max(0, first - Page), Math.Min(_shown.Lines - 1, last + Page));
            _numbers.Text = string.Join('\n', Enumerable.Range(_numbered.First, _numbered.Last - _numbered.First + 1).Select(_shown.Number));
            _numbers.Margin = new(0, Above + _numbered.First * Row, Gap, 0);
        }
        Paint();
    }

    /// <summary>The keys move it. Nobody has to be shown where they are before they were used.</summary>
    public void Take() => _text.Focus(FocusState.Pointer);

    /// <summary>What is marked is let go.</summary>
    /// <returns>Whether there was any of it.</returns>
    public bool Unmark()
    {
        if (_text.SelectedText == "") return false;
        _text.Select(_text.ContentStart, _text.ContentStart);
        return true;
    }

    private static bool Down(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    /// <summary>What is marked, as it is written.</summary>
    private bool Copy() => _text.SelectedText != "" && Parts.Take(_shown.Written(Start, Letter(_text.SelectionEnd)));

    private void Ask(UIElement sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        var byHand = e.TryGetPosition(_way, out var at);
        var menu = Parts.Menu();
        if (_text.SelectedText != "") menu.Items.Add(Parts.Item("Copy", () => Copy(), "Ctrl+C"));
        menu.Items.Add(Parts.Item("Select All", _text.SelectAll, "Ctrl+A"));
        // What is marked is seen as long as the text has the keys.
        menu.ShowAt(_way, new FlyoutShowOptions { Position = byHand ? at : new(_gutter.ActualWidth, 24), ShowMode = byHand ? FlyoutShowMode.Transient : FlyoutShowMode.Standard });
    }

    private void Moved(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(_way);
        _hand = point.Position;
        if (e.Pointer.PointerDeviceType != PointerDeviceType.Mouse || !point.Properties.IsLeftButtonPressed || Past == default) { _further.Stop(); return; }
        // Over the first line the text itself would let go of all.
        Mark();
        if (!_further.IsEnabled) _further.Start();
    }

    /// <summary>How far the pointer is past the edges.</summary>
    private (double X, double Y) Past => (Over(_hand.X, _gutter.ActualWidth, _way.ViewportWidth), Over(_hand.Y, Room, _way.ViewportHeight));

    private static double Over(double at, double from, double to) => at < from ? Math.Max(at - from, -Most) : at > to ? Math.Min(at - to, Most) : 0;

    private void Further()
    {
        var (x, y) = Past;
        _way.ChangeView(_way.HorizontalOffset + x, _way.VerticalOffset + y, null, disableAnimation: true);
        Mark();
    }

    /// <summary>From where it was pressed to where the pointer is.</summary>
    private void Mark()
    {
        var hand = Under(_hand);
        _text.Select(At(Math.Min(_from, hand)), At(Math.Max(_from, hand)));
    }

    /// <summary>The letter there, or the nearest one in view.</summary>
    private int Under(Point at)
    {
        var x = Math.Clamp(at.X, _gutter.ActualWidth, _way.ViewportWidth) - _gutter.ActualWidth + _way.HorizontalOffset;
        var y = Math.Clamp(Math.Clamp(at.Y, Room, _way.ViewportHeight) + _way.VerticalOffset - Room - Above, 0, _shown.Lines * Row - 1);
        var page = (int)(y / Row) / _page;
        var there = new Point(x, y - page * _page * Row);
        return Letter(_pages.Children[page] is RichTextBlockOverflow over ? over.GetPositionFromPoint(there) : _text.GetPositionFromPoint(there));
    }

    // MARK: What is looked for

    /// <summary>What is marked in it, as far as that is something to look for. A word that was pressed twice has the space after it.</summary>
    public string? Marked => _text.SelectedText.TrimEnd(' ') is { Length: > 0 } text && !text.AsSpan().ContainsAny('\r', '\n') ? text : null;

    /// <summary>How often the word is there, and which of them is meant, from 1.</summary>
    public (int Count, int At) Found => (_found.Count, _found.Count == 0 ? 0 : _current + 1);

    /// <summary>So much of its top lies under something. The first line can be moved out from there, and nothing moves until then.</summary>
    public double Room
    {
        get;
        set
        {
            var by = value - field;
            // A short file has to be as high as the window, or there is no way to move it.
            (_all.Margin, _all.MinHeight) = (new(0, field = value, 0, 0), value > 0 ? _way.ViewportHeight : 0);
            UpdateLayout();
            _way.ChangeView(null, Math.Max(0, _way.VerticalOffset + by), null, disableAnimation: true);
        }
    }

    /// <summary>Every place this word is at: the first after what is marked is meant.</summary>
    public void Find(string word)
    {
        _word = word;
        Look(from: Start);
        Bring();
    }

    /// <summary>Nothing is looked for any more. The place that was meant is marked.</summary>
    public void Stop()
    {
        if (_found.Count > 0) _text.Select(At(_found[_current]), At(_found[_current] + _word.Length));
        _word = "";
        Look(from: 0);
    }

    public void Next(int by)
    {
        if (_found.Count == 0) return;
        _current = (_current + by + _found.Count) % _found.Count;
        Paint();
        Bring();
    }

    private void Look(int from)
    {
        _found = _shown.Places(_word, ..);
        _current = Math.Max(0, _found.TakeWhile(one => one < from).Count() is var before && before < _found.Count ? before : 0);
        Paint();
    }

    /// <summary>Where the marked text begins.</summary>
    private int Start => Letter(_text.SelectionStart);

    private int Letter(TextPointer? at) => at == null ? 0 : Math.Clamp(at.Offset - _text.ContentStart.Offset - Lead, 0, _shown.Text.Length);

    private TextPointer At(int letter) => _text.ContentStart.GetPositionAtOffset(letter + Lead, LogicalDirection.Forward);

    /// <summary>What was found, or else the other places of a marked word, as far as they are in view.</summary>
    private void Paint()
    {
        _marks.Children.Clear();
        var first = (int)((_way.VerticalOffset - Room - Above) / Row);
        var seen = _shown.Of(first, first + (int)(_way.ViewportHeight / Row) + 1);
        if (_word != "") Mark(_shown.Places(_word, seen), _word.Length, Yellow, at => _found.Count > 0 && at == _found[_current] ? 0.55 : 0.2);
        else if (Marked is { } word && CodeText.IsWord(word)) Mark(_shown.Places(word, seen, exact: true), word.Length, Inks.Of("fg"), at => at == Start ? 0 : 0.12);
    }

    /// <summary>What is in view of these. There can be thousands in one long line, and where a letter stands takes time to find.</summary>
    private void Mark(IReadOnlyList<int> places, int length, Brush ground, Func<int, double> strength)
    {
        var (left, right) = (_way.HorizontalOffset, _way.HorizontalOffset + _way.ViewportWidth - _gutter.ActualWidth);
        foreach (var line in places.GroupBy(_shown.Line))
        {
            var here = line.ToArray();
            var (from, to) = (0, here.Length);
            while (from < to)
            {
                var half = (from + to) / 2;
                if (Edge(here[half] + length, LogicalDirection.Backward) < left) from = half + 1; else to = half;
            }
            for (; from < here.Length && Edge(here[from], LogicalDirection.Forward) is var x && x < right; from++)
            {
                var mark = new Rectangle { Width = Math.Max(0, Edge(here[from] + length, LogicalDirection.Backward) - x), Height = Row, RadiusX = 2, RadiusY = 2, Fill = ground, Opacity = strength(here[from]) };
                Canvas.SetLeft(mark, x);
                Canvas.SetTop(mark, Above + line.Key * Row);
                _marks.Children.Add(mark);
            }
        }

        double Edge(int at, LogicalDirection side) => At(at).GetCharacterRect(side).X;
    }

    /// <summary>The place that is meant comes into view.</summary>
    private void Bring()
    {
        if (_found.Count == 0) return;
        var place = At(_found[_current]).GetCharacterRect(LogicalDirection.Forward);
        var top = Room + Above + _shown.Line(_found[_current]) * Row;
        if (top < _way.VerticalOffset + Room || top + Row > _way.VerticalOffset + _way.ViewportHeight) _way.ChangeView(null, top - _way.ViewportHeight / 2, null, disableAnimation: true);
        var (left, seen) = (place.Left, _way.ViewportWidth - _gutter.ActualWidth);
        if (left < _way.HorizontalOffset || left + 80 > _way.HorizontalOffset + seen) _way.ChangeView(Math.Max(0, left - seen / 2), null, null, disableAnimation: true);
    }
}
