using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Servera.Core;
using Servera.Core.Log;
using Servera.Look;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace Servera.Log;

/// <summary>
/// Lines of a log: the clock time, what was said, a red bar beside an error and nothing else coloured. It stays at the newest line
/// until someone reads further up; then a way back stands at its foot. Only the lines in sight are drawn, so thousands of them are
/// no trouble.
/// </summary>
internal sealed partial class LogView : UserControl
{
    /// <summary>Under the last line, and how close to it is still at the end.</summary>
    private const double Foot = 12, AtEnd = 24;
    private readonly LogPen _pen = new();
    private readonly LogLayout _layout;
    private readonly CanvasVirtualControl _canvas = new();
    private readonly ScrollViewer _way;
    private readonly Border _edge = new() { Height = 12, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    private readonly Button _newest;
    private readonly DispatcherTimer _further = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private IReadOnlyList<LogLine> _lines = Array.Empty<LogLine>();
    private string _word = "";
    /// <summary>It goes on to every new line.</summary>
    private bool _follows = true;
    /// <summary>How far down it is, or is going to be with the next frame.</summary>
    private double _at;
    /// <summary>How long it was and how much of it could be seen, when it last moved.</summary>
    private (double Long, double Seen) _room;
    /// <summary>It gets another height with the next layout, and goes there then.</summary>
    private bool _grows;
    private double? _then;
    /// <summary>The line it glides to.</summary>
    private long? _aim;
    private (LogSpot From, LogSpot To)? _marked;
    /// <summary>Where the pointer was pressed, and where on the page it is now.</summary>
    private (LogSpot Spot, Point At)? _press;
    private Point _pointer;

    public LogView()
    {
        _layout = new(_pen.Rows);
        _way = new() { Content = new Letters(_canvas), HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsTabStop = false };
        _newest = Newest();
        Content = new Grid { Children = { _way, _edge, _newest } };
        (IsTabStop, UseSystemFocusVisuals, FocusVisualMargin) = (true, true, new(4));
        this.Named("Log");
        _canvas.RegionsInvalidated += Draw;
        _way.ViewChanged += (_, e) =>
        {
            if (!e.IsIntermediate) _aim = null;
            if (!_grows) Moved(_way.VerticalOffset);
        };
        _way.SizeChanged += (_, _) => Lay();
        _canvas.SizeChanged += Grown;
        _further.Tick += (_, _) => Drag();
        ContextRequested += Ask;
        Unloaded += (_, _) => _further.Stop();
        Dress();
    }

    /// <summary>Nobody reads it any more. Its canvas and whoever listens to it hold each other, and would stay for good.</summary>
    public void Close()
    {
        if (_way.Content == null) return;
        _further.Stop();
        _way.Content = null;
        _canvas.RegionsInvalidated -= Draw;
        _canvas.SizeChanged -= Grown;
        _canvas.RemoveFromVisualTree();
    }

    /// <summary>Room at both sides of the lines.</summary>
    public double Inset { get; set { if (field != value) { field = value; _newest.Margin = new(0, 0, Math.Max(20, value), 24); Lay(); } } } = 20;

    /// <param name="word">What was searched for: it is marked wherever it stands.</param>
    public void Say(IReadOnlyList<LogLine> lines, string word)
    {
        (_lines, _word) = (lines, word);
        Lay();
    }

    /// <summary>Brings a line to the top, and stays there while others come.</summary>
    public void Go(long line)
    {
        if (_layout.Place(line) is not { } place) return;
        _follows = false;
        if (To(_layout.Items[place].Y - Foot, glides: true)) _aim = line;
    }

    /// <returns>Whether something was marked, and is not any more.</returns>
    public bool Unmark()
    {
        if (_marked == null) return false;
        Mark(null);
        return true;
    }

    // MARK: Where it is

    private double End => Math.Max(0, _canvas.Height - _way.ActualHeight);

    private void Lay()
    {
        if (_way.ActualWidth < 1 || _way.ActualHeight < 1 || _way.Content == null) return;
        // What is read stays where it is, and what it glides to is still where it glides.
        var read = _follows ? null : (_aim is { } aim ? _layout.Place(aim) : _layout.At(_at + 24)) is { } first ? _layout.Items[first] : null;
        var above = read == null ? 0 : _aim == null ? read.Y - _at : Foot;
        _layout.Lay(_lines, _way.ActualWidth, Inset, _pen.Letter, _pen.Row);
        var height = Math.Max(_way.ActualHeight, _layout.Height + Foot);
        // It may have been about to get another one, and does not now.
        _grows = Math.Abs(_canvas.ActualHeight - height) >= 1;
        _canvas.Height = height;
        _canvas.Invalidate();
        if (_follows) To(End);
        // Lines that come at the end move nothing.
        else if (read != null && _layout.Items.Count > 0 && _layout.Items[_layout.Place(read.Line.Id) ?? 0].Y is var y && y != read.Y) To(y - above);
        if (!_grows && _then is { } then) To(then);
        Look();
    }

    /// <summary>Only now there is as far to go as it is long.</summary>
    private void Grown(object sender, SizeChangedEventArgs e)
    {
        if (!_grows) return;
        _grows = false;
        // Where it was on its way to, or where it is by now: what it said of that meanwhile was not heard.
        if (_then is { } then) To(then); else Moved(_way.VerticalOffset);
    }

    /// <returns>Whether it is on its way there. It says itself where it is then.</returns>
    private bool To(double y, bool glides = false)
    {
        y = Math.Clamp(y, 0, End);
        glides &= Motion.On && !_grows;
        (_aim, _then) = (null, _grows ? y : null);
        if (!_grows) _way.ChangeView(null, y, null, disableAnimation: !glides);
        if (!glides) _at = y;
        return glides;
    }

    private void Moved(double at)
    {
        var (was, room) = (_at, (_canvas.Height, _way.ActualHeight));
        var fits = room != _room;
        (_at, _room) = (at, room);
        // Someone reads further up, or came back to the end. In a window of another size it is moved without anybody, and on its
        // way to a line it only comes past.
        if (_aim != null) { }
        else if (at >= End - AtEnd) _follows = true;
        else if (fits && _follows) DispatcherQueue.TryEnqueue(() => { if (_follows) To(End); });
        else if (at < was) _follows = false;
        Look();
    }

    private void Look()
    {
        var away = End - _at > AtEnd ? Visibility.Visible : Visibility.Collapsed;
        if (_newest.Visibility == away) return;
        _newest.Visibility = away;
        if (away == Visibility.Visible) _ = Motion.To(_newest, "Opacity", 1, "surface", from: 0);
    }

    private Button Newest()
    {
        var word = Text.Say("Newest", "caption", weight: Microsoft.UI.Text.FontWeights.Medium);
        var both = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new(12, 0, 16, 0), Children = { Icons.Drawn(Icons.ArrowDown, 16, Inks.Of("fg")), word } };
        var ground = new Border { Height = 36, CornerRadius = new(18), Background = Inks.Of("surface", Ground.Over), BorderBrush = Inks.Of("border-strong"), BorderThickness = new(1), Child = both };
        var button = Parts.Quiet(ground, "Newest");
        (button.HorizontalAlignment, button.VerticalAlignment, button.Margin, button.Visibility) = (HorizontalAlignment.Right, VerticalAlignment.Bottom, new(0, 0, 20, 24), Visibility.Collapsed);
        button.Click += (_, _) =>
        {
            // It goes away with its press, and the keys stay with the lines.
            Focus(FocusState.Programmatic);
            _follows = true;
            To(End, glides: End - _at < 2 * _way.ActualHeight);
        };
        return button;
    }

    // MARK: Drawing

    /// <summary>The lines go under the top edge as if they faded out there, into the page's ground, light or dark.</summary>
    public void Dress()
    {
        var bg = Inks.Colour("bg");
        _edge.Background = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1), GradientStops = { new() { Color = bg }, new() { Color = Windows.UI.Color.FromArgb(0, bg.R, bg.G, bg.B), Offset = 1 } } };
        _canvas.Invalidate();
    }

    private void Draw(CanvasVirtualControl canvas, CanvasRegionsInvalidatedEventArgs e)
    {
        var marked = Marked;
        foreach (var region in e.InvalidatedRegions)
        {
            using var to = canvas.CreateDrawingSession(region);
            to.TextAntialiasing = Microsoft.Graphics.Canvas.Text.CanvasTextAntialiasing.Grayscale;
            for (var i = _layout.At(region.Top) ?? int.MaxValue; i < _layout.Items.Count && _layout.Items[i].Y < region.Bottom; i++)
            {
                var item = _layout.Items[i];
                _pen.Write(to, _layout, item, (region.Top, region.Bottom), _word, LogLayout.Marked(marked, i, item.Line.Text.Length));
            }
        }
    }

    // MARK: Marking

    private ((int Place, int At) From, (int Place, int At) To)? Marked => _marked is var (from, to) ? _layout.Marked(from, to) : null;

    private void Mark((LogSpot From, LogSpot To)? marked)
    {
        if (_marked == marked) return;
        _marked = marked;
        _canvas.Invalidate();
    }

    private LogSpot? Spot(Point at) => _layout.Spot(at.X, at.Y, _pen.Closest);

    protected override void OnPointerPressed(PointerRoutedEventArgs e)
    {
        var now = e.GetCurrentPoint(_canvas);
        // A finger moves the lines.
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Touch || !now.Properties.IsLeftButtonPressed) return;
        Focus(FocusState.Pointer);
        e.Handled = true;
        if (Spot(now.Position) is not { } spot) return;
        if (e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift) && _marked is { } marked) Mark(marked with { To = spot }); else Mark(null);
        _press = (_marked?.From ?? spot, now.Position);
        CapturePointer(e.Pointer);
    }

    protected override void OnPointerMoved(PointerRoutedEventArgs e)
    {
        if (_press is not { } press) return;
        var at = e.GetCurrentPoint(_canvas).Position;
        if (_marked == null && Math.Abs(at.X - press.At.X) + Math.Abs(at.Y - press.At.Y) <= 3) return;
        _pointer = e.GetCurrentPoint(_way).Position;
        _further.Start();
        if (Spot(at) is { } spot) Mark((press.Spot, spot));
    }

    /// <summary>Held above the first line in sight or below the last one, it goes on in that way.</summary>
    private void Drag()
    {
        var past = _pointer.Y < 0 ? _pointer.Y : Math.Max(0, _pointer.Y - _way.ActualHeight);
        if (_press is not { } press || past == 0) { _further.Stop(); return; }
        if (past < 0) _follows = false;
        To(_at + past / 3);
        if (Spot(new(_pointer.X, _at + _pointer.Y)) is { } spot) Mark((press.Spot, spot));
    }

    protected override void OnPointerReleased(PointerRoutedEventArgs e) => ReleasePointerCapture(e.Pointer);

    protected override void OnPointerCaptureLost(PointerRoutedEventArgs e)
    {
        _press = null;
        _further.Stop();
    }

    private void All()
    {
        if (_layout.Items is not [var first, ..] || _layout.Items is not [.., var last]) return;
        Mark((new(first.Line.Id, 0), new(last.Line.Id, last.Line.Text.Length)));
    }

    /// <param name="line">The one that is meant where nothing is marked.</param>
    private void Copy(LogSpot? line = null)
    {
        if (Marked is { } marked) Parts.Take(_layout.Text(marked));
        else if (line is { } spot && _layout.Place(spot.Line) is { } place) Parts.Take(_layout.Items[place].Line.Text);
    }

    private void Ask(UIElement sender, ContextRequestedEventArgs e)
    {
        if (_layout.Items.Count == 0) return;
        e.Handled = true;
        var menu = Parts.Menu();
        var byHand = e.TryGetPosition(_canvas, out var at);
        var line = byHand ? Spot(at) : null;
        if (line != null || Marked != null) menu.Items.Add(Parts.Item("Copy", () => Copy(line), "Ctrl+C"));
        menu.Items.Add(Parts.Item("Select All", All, "Ctrl+A"));
        menu.ShowAt(byHand ? _canvas : this, new FlyoutShowOptions { Position = byHand ? at : new(Inset, 24) });
    }

    // MARK: The keys

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        // With Alt they lead back and forward, and a step farther away.
        if (e.KeyStatus.IsMenuKeyDown) return;
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        var page = _way.ActualHeight - 2 * _pen.Row;
        switch (e.Key)
        {
            case VirtualKey.C when ctrl: Copy(); break;
            case VirtualKey.A when ctrl: All(); break;
            case VirtualKey.Up when !ctrl: Read(_at - 3 * _pen.Row); break;
            case VirtualKey.Down when !ctrl: Read(_at + 3 * _pen.Row); break;
            case VirtualKey.PageUp: Read(_at - page); break;
            case VirtualKey.PageDown: Read(_at + page); break;
            case VirtualKey.Home: Read(0); break;
            case VirtualKey.End: Read(End); break;
            default: return;
        }
        e.Handled = true;

        void Read(double y)
        {
            _follows = y >= End - AtEnd;
            To(y);
            Look();
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new LogPeer(this);

    /// <summary>The lines in sight, and where on the page each is.</summary>
    internal IEnumerable<(LogLine Line, Rect Box)> InSight()
    {
        for (var i = _layout.At(_at) ?? int.MaxValue; i < _layout.Items.Count && _layout.Items[i].Y < _at + _way.ActualHeight; i++)
        {
            var item = _layout.Items[i];
            var (top, bottom) = (Math.Max(0, item.Y - _at), Math.Min(_way.ActualHeight, item.Bottom - _at));
            if (bottom > top) yield return (item.Line, new(0, top, _way.ActualWidth, bottom - top));
        }
    }

    /// <summary>What is written there can be marked: the pointer says so.</summary>
    private sealed partial class Letters : Grid
    {
        public Letters(CanvasVirtualControl canvas)
        {
            Children.Add(canvas);
            ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.IBeam);
        }
    }
}
