using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Servera.Core;
using Servera.Look;
using Windows.Foundation;
using Windows.System;
using Windows.UI.ViewManagement;
using Canvas = Microsoft.UI.Xaml.Controls.Canvas;

namespace Servera.Data;

/// <summary>A name in a list beside what it opens.</summary>
/// <param name="Cut">Where the part of a long name begins that stays when the rest has no room: user:1 and user:2 differ there.</param>
/// <param name="Left">How long it stays.</param>
/// <param name="Word">What it is.</param>
/// <param name="Code">It is written as a program does.</param>
/// <param name="Told">It has no name: this says what it is.</param>
/// <param name="Heading">It opens nothing, and says what the ones under it belong to.</param>
internal sealed record NameRow(string Id, string Name, int Cut = 0, string? Left = null, string? Word = null, bool Code = false, bool Told = false, bool Heading = false);

/// <summary>Names one under the other, as many as there are: only the ones in the window are made.</summary>
internal sealed partial class NameList : UserControl
{
    private const int Ahead = 6;
    private const double Foot = 24;
    private readonly double _tall = Math.Round(36 * Math.Max(1, new UISettings().TextScaleFactor));
    private readonly Canvas _room = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly ScrollViewer _way;
    private readonly Dictionary<int, Line> _shown = [];
    private readonly Stack<Line> _spare = [];
    private readonly Action<string> _choose;
    private IReadOnlyList<NameRow> _rows = Array.Empty<NameRow>();
    private double[] _tops = [0];
    private bool _brought;

    public NameList(string name, Action<string> choose)
    {
        // The arrows go on from the name that was pressed.
        _choose = id => { Focus(FocusState.Pointer); choose(id); };
        _way = new() { Content = _room, IsTabStop = false, HorizontalScrollMode = ScrollMode.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Content = _way;
        (IsTabStop, UseSystemFocusVisuals, FocusVisualMargin) = (true, true, new(4));
        this.Named(name);
        _way.ViewChanged += (_, _) => Place();
        _way.SizeChanged += (_, _) => Place();
    }

    /// <summary>Its last names have come close to the window.</summary>
    public Action? Ends { get; set; }

    /// <summary>The one that is open.</summary>
    public string? Open
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            foreach (var line in _shown.Values) line.On = line.Row?.Id == value;
            if (value != null && _way.ActualHeight > 0) Bring(value);
        }
    }

    public void Say(IReadOnlyList<NameRow> rows)
    {
        _rows = rows;
        _tops = new double[rows.Count + 1];
        // The first heading stands where the grid beside it has its names, and every name beside a row.
        for (var i = 0; i < rows.Count; i++) _tops[i + 1] = _tops[i] + _tall + (i == 0 && rows[0].Heading ? 4 : 0);
        _room.Height = _tops[^1] + Foot;
        Place();
        if (!_brought && Open != null && _way.ActualHeight > 0) Bring(Open);
    }

    /// <summary>Its names are others now: they are seen from the first, or from where the open one is among them.</summary>
    public void Top()
    {
        _way.ChangeView(null, 0, null, disableAnimation: true);
        if (Open != null) Bring(Open);
    }

    private void Bring(string id)
    {
        if (_rows.ToList().FindIndex(one => one.Id == id && !one.Heading) is not (>= 0 and var at)) return;
        _brought = true;
        double top = _tops[at], bottom = _tops[at + 1], seen = _way.ActualHeight, now = _way.VerticalOffset;
        if (top >= now && bottom <= now + seen) return;
        UpdateLayout();
        _way.ChangeView(null, top < now ? top : bottom - seen + 4, null, disableAnimation: true);
    }

    /// <summary>Puts the names that are in the window into their places.</summary>
    private void Place()
    {
        if (_way.ActualHeight <= 0) return;
        double top = _way.VerticalOffset, bottom = top + _way.ActualHeight;
        int from = Math.Max(0, At(top) - Ahead), to = Math.Min(_rows.Count, At(bottom) + 1 + Ahead);
        foreach (var gone in _shown.Keys.Where(i => i < from || i >= to).ToArray())
        {
            _spare.Push(_shown[gone]);
            _shown[gone].Visibility = Visibility.Collapsed;
            _shown.Remove(gone);
        }
        for (var i = from; i < to; i++)
        {
            if (!_shown.TryGetValue(i, out var line))
            {
                if (!_spare.TryPop(out line)) _room.Children.Add(line = new Line(_choose));
                (_shown[i], line.Visibility) = (line, Visibility.Visible);
            }
            line.Show(_rows[i], _rows[i].Id == Open);
            Canvas.SetTop(line, _tops[i]);
            (line.Width, line.Height) = (_way.ActualWidth, _tops[i + 1] - _tops[i]);
        }
        if (!_brought && Open != null) Bring(Open);
        if (_rows.Count > 0 && bottom > _tops[^1] - 4 * _tall) Ends?.Invoke();
    }

    /// <summary>The name at a height.</summary>
    private int At(double y) => Math.Clamp(Array.BinarySearch(_tops, y) is var at && at >= 0 ? at : ~at - 1, 0, Math.Max(0, _rows.Count - 1));

    /// <summary>What is open follows the arrows.</summary>
    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (e.KeyStatus.IsMenuKeyDown || _rows.Count == 0) return;
        var at = _rows.ToList().FindIndex(one => one.Id == Open && !one.Heading);
        var page = Math.Max(1, (int)(_way.ActualHeight / _tall) - 1);
        (int From, int By)? way = e.Key switch
        {
            VirtualKey.Down => (at + 1, 1),
            VirtualKey.Up => (at < 0 ? 0 : at - 1, -1),
            VirtualKey.PageDown => (Math.Min(_rows.Count - 1, at + page), -1),
            VirtualKey.PageUp => (Math.Max(0, at - page), 1),
            VirtualKey.Home => (0, 1),
            VirtualKey.End => (_rows.Count - 1, -1),
            _ => null,
        };
        if (way is not var (next, by)) return;
        e.Handled = true;
        // A heading is passed over.
        while (next >= 0 && next < _rows.Count && _rows[next].Heading) next += by;
        if (next >= 0 && next < _rows.Count && next != at) _choose(_rows[next].Id);
    }

    /// <summary>One of them, which is another one when it is needed elsewhere.</summary>
    private sealed partial class Line : UserControl
    {
        private readonly Border _ground = new() { Padding = new(14, 0, 14, 0) };
        private readonly Button _button;
        private readonly NameText _name = new();
        private readonly TextBlock _left = Text.Say("", "micro", "fg-subtle").Digits(), _word = Text.Say("", "micro", "fg-subtle"), _heading = Text.Say("", "caption", "fg-subtle");
        private readonly ColumnDefinition _end = new() { Width = GridLength.Auto };
        private bool _near;

        public Line(Action<string> choose)
        {
            Grid.SetColumn(_left, 1);
            Grid.SetColumn(_word, 2);
            _word.HorizontalAlignment = HorizontalAlignment.Right;
            _ground.Child = new Grid { ColumnSpacing = 12, ColumnDefinitions = { new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto }, _end }, Children = { _name, _left, _word } };
            // The keys are on the list, and lead from one to the next.
            _button = new Button { Content = _ground, IsTabStop = false, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch }.Bare();
            _button.Click += (_, _) => { if (Row != null) choose(Row.Id); };
            _button.PointerEntered += (_, _) => { _near = true; Dress(); };
            _button.PointerExited += (_, _) => { _near = false; Dress(); };
            (_heading.VerticalAlignment, _heading.Margin) = (VerticalAlignment.Top, new(14, 10, 14, 4));
            AutomationProperties.SetHeadingLevel(_heading, AutomationHeadingLevel.Level3);
            Content = new Grid { Margin = new(20, 0, 12, 0), Children = { _button, _heading } };
            IsTabStop = false;
            SizeChanged += (_, e) => _button.CornerRadius = _ground.CornerRadius = new(e.NewSize.Height / 2);
        }

        public NameRow? Row { get; private set; }

        public bool On { get; set { if (field != value) { field = value; Dress(); } } }

        public void Show(NameRow row, bool on)
        {
            if (Row != row)
            {
                Row = row;
                (_button.Visibility, _heading.Visibility) = row.Heading ? (Visibility.Collapsed, Visibility.Visible) : (Visibility.Visible, Visibility.Collapsed);
                if (row.Heading) _heading.Text = row.Name;
                else
                {
                    _name.Say(row);
                    (_left.Text, _word.Text) = (row.Left ?? "", row.Word ?? "");
                    _left.Visibility = row.Left == null ? Visibility.Collapsed : Visibility.Visible;
                    _word.Visibility = row.Word == null ? Visibility.Collapsed : Visibility.Visible;
                    _end.MinWidth = row.Code ? 62 : 0;
                    _button.Named(string.Join(", ", new[] { row.Name, row.Word, row.Left }.OfType<string>()));
                    ToolTipService.SetToolTip(_button, row.Name);
                }
            }
            On = on;
            Dress();
        }

        private void Dress()
        {
            _ground.Background = On ? Inks.Of("surface-2") : _near ? Inks.Of("bg-subtle") : null;
            _name.Lit = On || Row?.Code == true;
            AutomationProperties.SetItemStatus(_button, On ? "Open" : "");
        }
    }

    /// <summary>A name that ends where its room does, and keeps its last part.</summary>
    private sealed partial class NameText : Panel
    {
        private readonly TextBlock _start = Text.Say("", weight: FontWeights.Medium), _end = Text.Say("", "caption");

        public NameText()
        {
            Children.Add(_start);
            Children.Add(_end);
            VerticalAlignment = VerticalAlignment.Center;
        }

        public bool Lit { set => _start.Foreground = Inks.Of(_told ? "fg-subtle" : _parted || !value ? "fg-muted" : "fg"); }
        private bool _parted, _told;

        public void Say(NameRow row)
        {
            (_parted, _told) = (row.Cut > 0, row.Told);
            foreach (var part in new[] { _start, _end })
            {
                (part.FontFamily, part.FontSize) = (row.Code && !row.Told ? Text.Code : Text.Inter, DesignTokens.Type(row.Code ? "caption" : "body"));
                (part.FontWeight, part.FontStyle) = (row.Code ? FontWeights.Normal : FontWeights.Medium, row.Told ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal);
            }
            (_start.Text, _end.Text) = _parted ? (row.Name[..row.Cut], row.Name[row.Cut..]) : (row.Name, "");
        }

        protected override Size MeasureOverride(Size available)
        {
            _end.Measure(available);
            _start.Measure(new(Math.Max(0, available.Width - _end.DesiredSize.Width), available.Height));
            return new(Math.Min(available.Width, _start.DesiredSize.Width + _end.DesiredSize.Width), Math.Max(_start.DesiredSize.Height, _end.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size size)
        {
            var start = Math.Min(_start.DesiredSize.Width, Math.Max(0, size.Width - _end.DesiredSize.Width));
            _start.Arrange(new(0, 0, start, size.Height));
            _end.Arrange(new(start, 0, Math.Min(_end.DesiredSize.Width, size.Width), size.Height));
            return size;
        }
    }
}

/// <summary>A field that narrows the list under it.</summary>
internal sealed partial class FindField : UserControl
{
    private readonly TextBox _text;
    private readonly Border _ground;

    /// <param name="name">What it searches, for who hears it.</param>
    /// <param name="enter">Return opens the first that was found.</param>
    public FindField(string name, string prompt, Action<string> find, Action enter)
    {
        _text = new TextBox { Style = (Style)Application.Current.Resources["Line"], FontFamily = Text.Inter, FontSize = DesignTokens.Type("body"), Foreground = Inks.Of("fg"), IsSpellCheckEnabled = false }.Named(name);
        var says = Text.Say(prompt, ink: "fg-subtle");
        says.IsHitTestVisible = false;
        AutomationProperties.SetAccessibilityView(says, AccessibilityView.Raw);
        var clear = Parts.Quiet(new Grid { Width = 28, Height = 28, Children = { Icons.Drawn(Icons.X, 14, Inks.Of("fg-muted")) } }, "Clear", "Clear");
        (clear.MinHeight, clear.Visibility, clear.VerticalAlignment) = (28, Visibility.Collapsed, VerticalAlignment.Center);
        clear.Click += (_, _) => { _text.Text = ""; Take(); };
        var line = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = new(1, GridUnitType.Star) }, new() { Width = GridLength.Auto } }, Children = { Icons.Drawn(Icons.Search, 16, Inks.Of("fg-subtle")), _text, says, clear } };
        Grid.SetColumn(_text, 1);
        Grid.SetColumn(says, 1);
        Grid.SetColumn(clear, 2);
        _ground = new() { Height = 36, CornerRadius = new(18), Padding = new(12.5, 0, 2.5, 0), BorderThickness = new(1.5), Child = line };
        // Also beside its words it is the field.
        _ground.Tapped += (_, _) => Take();
        Content = _ground;
        IsTabStop = false;
        _text.TextChanged += (_, _) =>
        {
            says.Visibility = _text.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = _text.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            find(_text.Text);
        };
        _text.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape && _text.Text != "") _text.Text = ""; else if (e.Key == VirtualKey.Enter) enter(); else return;
            e.Handled = true;
        };
        _text.GotFocus += (_, _) => Wear(true);
        _text.LostFocus += (_, _) => Wear(false);
        Wear(false);
    }

    public string Value => _text.Text;

    public void Take()
    {
        _text.Focus(FocusState.Programmatic);
        _text.SelectAll();
    }

    private void Wear(bool on) => (_ground.Background, _ground.BorderBrush) = (Inks.Of(on ? "bg" : "field"), Inks.Of(on ? "fg" : "field"));
}
